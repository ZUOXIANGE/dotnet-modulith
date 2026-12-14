import { onMounted, onUnmounted } from 'vue'

/** 预签名图片加载失败事件名 */
export const IMAGE_EXPIRED_EVENT = 'presigned-image-expired'

/**
 * 为预签名图片生成带失败兜底的属性
 * 预签名地址有有效期，过期后 <img> 返回 403，
 * 此处隐藏破损图标并派发事件，由页面重新拉取数据换取新地址
 * @param src 预签名地址
 * @param style 图片样式
 * @param alt 替代文本
 */
export function presignedImageProps(src: string, style: Record<string, string>, alt = '') {
  return {
    src,
    alt,
    style,
    onError: (event: Event) => {
      const target = event.target as HTMLImageElement | null
      if (target) {
        target.style.visibility = 'hidden'
      }
      window.dispatchEvent(new CustomEvent(IMAGE_EXPIRED_EVENT))
    }
  }
}

/**
 * 监听预签名图片过期事件
 * 同一轮内只触发一次，避免列表中多张图同时失效时重复拉取
 * @param handler 重新拉取数据的回调
 */
export function usePresignedImageRefresh(handler: () => void): void {
  let triggered = false

  const listener = () => {
    if (triggered) {
      return
    }
    triggered = true
    handler()
  }

  onMounted(() => window.addEventListener(IMAGE_EXPIRED_EVENT, listener))
  onUnmounted(() => window.removeEventListener(IMAGE_EXPIRED_EVENT, listener))
}
