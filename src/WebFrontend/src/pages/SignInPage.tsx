import { AuthForm } from '../components/AuthForm'
import { BrandHeader } from '../components/BrandHeader'
import { usePrototypeState } from '../contexts/PrototypeStateContext'

export function SignInPage() {
  const { prototypeState, setPrototypeState } = usePrototypeState()
  return (
    <main className="app-shell">
      <BrandHeader prototypeState={prototypeState} onPrototypeStateChange={setPrototypeState} />
      <section className="page-content" aria-label="Sign in">
        <AuthForm mode="sign-in" />
      </section>
    </main>
  )
}
