import { createContext, useContext, useState, type ReactNode } from 'react'
import { prototypeStates } from '../data/prototypeStates'

type PrototypeStateContextValue = {
  prototypeState: string
  setPrototypeState: (state: string) => void
}

const PrototypeStateContext = createContext<PrototypeStateContextValue | null>(null)

export function PrototypeStateProvider({ children }: { children: ReactNode }) {
  const [prototypeState, setPrototypeState] = useState<string>(prototypeStates[0])
  return <PrototypeStateContext.Provider value={{ prototypeState, setPrototypeState }}>{children}</PrototypeStateContext.Provider>
}

export function usePrototypeState() {
  const context = useContext(PrototypeStateContext)
  if (!context) throw new Error('usePrototypeState must be used within PrototypeStateProvider')
  return context
}
