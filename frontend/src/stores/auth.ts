import { defineStore } from 'pinia'
import { ref, computed } from 'vue'
import type { CurrentUser } from '@/utils/api'

const USER_STORAGE_KEY = 'currentUser'
const AVATAR_ACCESS_URL_KEY = 'currentUserAvatarAccessUrl'
const TOKEN_STORAGE_KEY = 'accessToken'

function readStoredUser(): CurrentUser | null {
  const raw = localStorage.getItem(USER_STORAGE_KEY)
  if (!raw) return null

  try {
    return JSON.parse(raw) as CurrentUser
  } catch {
    localStorage.removeItem(USER_STORAGE_KEY)
    return null
  }
}

export const useAuthStore = defineStore('auth', () => {
  const token = ref<string | null>(localStorage.getItem(TOKEN_STORAGE_KEY))
  const user = ref<CurrentUser | null>(readStoredUser())
  const avatarAccessUrl = ref<string | null>(localStorage.getItem(AVATAR_ACCESS_URL_KEY))

  const isLoggedIn = computed(() => !!token.value)
  const userName = computed(() => user.value?.displayName ?? user.value?.userName)

  function setAuth(accessToken: string, userInfo: CurrentUser) {
    token.value = accessToken
    user.value = userInfo
    localStorage.setItem(TOKEN_STORAGE_KEY, accessToken)
    localStorage.setItem(USER_STORAGE_KEY, JSON.stringify(userInfo))
  }

  function setUser(userInfo: CurrentUser) {
    user.value = userInfo
    localStorage.setItem(USER_STORAGE_KEY, JSON.stringify(userInfo))
  }

  function setAvatarAccessUrl(value: string | null) {
    avatarAccessUrl.value = value
    if (value) {
      localStorage.setItem(AVATAR_ACCESS_URL_KEY, value)
    } else {
      localStorage.removeItem(AVATAR_ACCESS_URL_KEY)
    }
  }

  /**
   * 仅清理本地登录态
   * 用于令牌失效等被动场景，此时后端会话已不可用，无需再调用登出接口
   */
  function clearSession() {
    token.value = null
    user.value = null
    avatarAccessUrl.value = null
    localStorage.removeItem(TOKEN_STORAGE_KEY)
    localStorage.removeItem(USER_STORAGE_KEY)
    localStorage.removeItem(AVATAR_ACCESS_URL_KEY)
  }

  return {
    token,
    user,
    avatarAccessUrl,
    isLoggedIn,
    userName,
    setAuth,
    setUser,
    setAvatarAccessUrl,
    clearSession
  }
})
