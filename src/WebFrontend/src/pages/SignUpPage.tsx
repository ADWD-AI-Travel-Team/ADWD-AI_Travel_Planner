import { useEffect } from 'react'
import { AuthForm } from '../components/AuthForm'
import { BrandHeader } from '../components/BrandHeader'
import { usePrototypeState } from '../contexts/PrototypeStateContext'

export function SignUpPage() {
  const { prototypeState, setPrototypeState } = usePrototypeState()

  useEffect(() => {
    const previousTitle = document.title
    document.title = 'AI Travel Planner | Sign up'
    return () => {
      document.title = previousTitle
    }
  }, [])

  return (
    <main className="app-shell">
      <BrandHeader prototypeState={prototypeState} onPrototypeStateChange={setPrototypeState} />
      <section className="page-content page-content-signup" aria-label="Create an account">
        <AuthForm mode="sign-up" />
      </section>
    </main>
  )
}
