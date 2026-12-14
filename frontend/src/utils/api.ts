import { useAuthStore } from '@/stores/auth'
import { ApiError, SESSION_EXPIRED_CODES } from '@/utils/apiCodes'

const BASE_URL = '/api'

export interface ApiResponse<T> {
  code: number
  msg: string
  data: T
}

let redirecting = false

/**
 * 登录态失效时统一清理并跳转登录页
 * 后端将 401 归一化为 HTTP 200 + code 401，因此必须按业务码判断而非 HTTP 状态码
 */
function handleSessionExpired(): void {
  if (redirecting) {
    return
  }

  redirecting = true
  const authStore = useAuthStore()
  authStore.clearSession()
  window.location.href = '/login'
}

async function request<T>(url: string, options: RequestInit = {}): Promise<ApiResponse<T>> {
  const authStore = useAuthStore()
  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
    ...(options.headers as Record<string, string>)
  }

  if (authStore.token) {
    headers['Authorization'] = `Bearer ${authStore.token}`
  }

  const response = await fetch(`${BASE_URL}${url}`, {
    ...options,
    headers
  })

  // 极少数未经 UseStatusCodePages 归一化的响应（如代理层错误）仍需兜底
  if (response.status === 401) {
    handleSessionExpired()
    throw new ApiError(401, 'unauthorized')
  }

  const body = await response.json() as ApiResponse<T>

  if (SESSION_EXPIRED_CODES.includes(body.code)) {
    handleSessionExpired()
    throw new ApiError(body.code, body.msg)
  }

  return body
}

export const api = {
  get<T>(url: string) {
    return request<T>(url)
  },
  post<T>(url: string, data?: unknown) {
    return request<T>(url, {
      method: 'POST',
      body: data ? JSON.stringify(data) : undefined
    })
  },
  put<T>(url: string, data?: unknown) {
    return request<T>(url, {
      method: 'PUT',
      body: data ? JSON.stringify(data) : undefined
    })
  },
  delete<T>(url: string) {
    return request<T>(url, { method: 'DELETE' })
  }
}

/**
 * 通知后端吊销当前会话
 * 后端会写入 Redis 会话吊销标记，仅清本地存储会让令牌在有效期内继续可用
 */
export async function logoutSession(): Promise<void> {
  try {
    await api.post<null>('/auth/logout')
  } catch {
    // 会话可能已失效，忽略错误，由调用方继续清理本地状态
  }
}

export interface UploadSessionResult {
  uploadId: string
  objectKey: string
  uploadUrl: string
  expiresAtUtc: string
}

export async function createUploadSession(
  fileName: string,
  contentType: string,
  purpose: 'book-cover' | 'user-avatar'
): Promise<UploadSessionResult> {
  const res = await api.post<UploadSessionResult>('/storage/upload/presign', {
    fileName,
    contentType,
    purpose
  })
  if (res.code !== 200 || !res.data) {
    throw new ApiError(res.code, res.msg)
  }
  return res.data
}

export async function uploadToPresignedUrl(uploadUrl: string, file: File): Promise<void> {
  const response = await fetch(uploadUrl, {
    method: 'PUT',
    body: file,
    headers: {
      'Content-Type': file.type || 'application/octet-stream'
    }
  })
  if (!response.ok) {
    throw new Error(`上传失败: ${response.status}`)
  }
}

/**
 * 带重试与重新签名的上传降级
 * presigned PUT 失败时，重新申请签名并重试，覆盖 URL 过期/临时网络错误
 */
export async function uploadWithRetry(
  file: File,
  purpose: 'book-cover' | 'user-avatar',
  maxAttempts = 2
): Promise<UploadSessionResult> {
  let lastError: Error | null = null
  for (let attempt = 0; attempt < maxAttempts; attempt++) {
    try {
      const session = await createUploadSession(file.name, file.type || 'application/octet-stream', purpose)
      await uploadToPresignedUrl(session.uploadUrl, file)
      return session
    } catch (e) {
      lastError = e instanceof Error ? e : new Error(String(e))
      if (attempt === maxAttempts - 1) break
      await new Promise(r => setTimeout(r, 500))
    }
  }
  throw lastError ?? new Error('上传失败')
}

export interface CurrentUser {
  id: string
  userName: string
  displayName: string
  email: string
  avatarUrl: string
  permissions: string[]
  roles: string[]
}

export async function setCurrentAvatar(uploadId: string): Promise<CurrentUser> {
  const res = await api.put<CurrentUser>('/auth/avatar', { uploadId })

  if (res.code !== 200 || !res.data) {
    throw new ApiError(res.code, res.msg)
  }

  return res.data
}

export async function getCurrentUser(): Promise<CurrentUser> {
  const res = await api.get<CurrentUser>('/auth/me')

  if (res.code !== 200 || !res.data) {
    throw new ApiError(res.code, res.msg)
  }

  return res.data
}

export async function getCurrentAvatarAccessUrl() {
  const res = await api.get<{
    avatarAccessUrl: string
    expiresAtUtc: string
  }>('/auth/avatar-access-url')

  if (res.code !== 200 || !res.data) {
    throw new ApiError(res.code, res.msg)
  }

  return res.data
}
