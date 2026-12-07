import { useState } from 'react'

export function usePasswordVisibility() {
  const [isVisible, setIsVisible] = useState(false)
  return [isVisible, () => setIsVisible((visible) => !visible)] as const
}
