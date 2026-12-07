import { useState, type FormEvent } from 'react'
import { useNavigate } from 'react-router-dom'
import { getPrototypeAuthMessage } from '../apis/auth'
import { usePasswordVisibility } from '../hooks/usePasswordVisibility'
import { authPrototypeDisclaimer } from '../utils/authCopy'

type AuthFormProps = {
  mode: 'sign-in' | 'sign-up'
}

type SignUpField = 'displayName' | 'email' | 'password'
type FormErrors = Partial<Record<SignUpField, string>>

export function AuthForm({ mode }: AuthFormProps) {
  const navigate = useNavigate()
  const [showPassword, togglePasswordVisibility] = usePasswordVisibility()
  const [message, setMessage] = useState('')
  const [fieldErrors, setFieldErrors] = useState<FormErrors>({})
  const isCreatingAccount = mode === 'sign-up'

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setFieldErrors({})

    if (isCreatingAccount) {
      const formData = new FormData(event.currentTarget)
      const displayName = String(formData.get('displayName') ?? '').trim()
      const email = String(formData.get('email') ?? '').trim()
      const password = String(formData.get('password') ?? '')
      const errors: FormErrors = {}

      if (displayName.length < 1 || displayName.length > 100) {
        errors.displayName = 'Display name must be 1–100 characters after trimming.'
      }

      if (
        email.length < 3
        || email.length > 254
        || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/u.test(email)
      ) {
        errors.email = 'Enter a valid email address (3–254 characters).'
      }

      if (
        password.length < 12
        || password.length > 128
        || !/\p{L}/u.test(password)
        || !/\p{Nd}/u.test(password)
      ) {
        errors.password = 'Password must be 12–128 characters and include at least one letter and one digit.'
      }

      if (Object.keys(errors).length > 0) {
        setFieldErrors(errors)
        setMessage('')
        return
      }
    }

    setMessage(getPrototypeAuthMessage())
  }

  return (
    <div className="auth-card">
      <h1>{isCreatingAccount ? 'Create an account' : 'Sign in'}</h1>
      <p className="intro">
        {isCreatingAccount
          ? 'Preview account registration for AI Travel Planner. Public Places browsing works without an account.'
          : 'Sign in to preview your traveler workspace. Public Places browsing remains available without signing in.'}
      </p>
      <form onSubmit={handleSubmit} noValidate={isCreatingAccount}>
        {isCreatingAccount && (
          <label className="field">
            <span>Display name</span>
            <input
              type="text"
              name="displayName"
              autoComplete="name"
              maxLength={100}
              placeholder="Minh Nguyen"
              aria-invalid={Boolean(fieldErrors.displayName)}
              aria-describedby={fieldErrors.displayName
                ? 'display-name-hint display-name-error'
                : 'display-name-hint'}
            />
            <span id="display-name-hint" className="field-hint">
              1–100 characters after trimming leading or trailing spaces.
            </span>
            {fieldErrors.displayName && (
              <span id="display-name-error" className="field-error" role="alert">
                {fieldErrors.displayName}
              </span>
            )}
          </label>
        )}
        <label className="field">
          <span>Email</span>
          <input
            type="email"
            name="email"
            autoComplete="email"
            maxLength={254}
            placeholder="name@domain.com"
            required
            aria-invalid={Boolean(fieldErrors.email)}
            aria-describedby={fieldErrors.email ? 'email-error' : undefined}
          />
          {fieldErrors.email && (
            <span id="email-error" className="field-error" role="alert">
              {fieldErrors.email}
            </span>
          )}
        </label>
        <label className="field">
          <span>Password</span>
          <span className="password-input">
            <input
              type={showPassword ? 'text' : 'password'}
              name="password"
              autoComplete={isCreatingAccount ? 'new-password' : 'current-password'}
              maxLength={128}
              required
              aria-invalid={Boolean(fieldErrors.password)}
              aria-describedby={isCreatingAccount
                ? fieldErrors.password ? 'password-hint password-error' : 'password-hint'
                : undefined}
            />
            <button
              type="button"
              className="show-password"
              onClick={togglePasswordVisibility}
              aria-pressed={showPassword}
              aria-label={showPassword ? 'Hide password' : 'Show password'}
            >
              {showPassword ? 'Hide' : 'Show'}
            </button>
          </span>
          {isCreatingAccount && (
            <span id="password-hint" className="field-hint">
              12–128 characters, including at least one letter and one digit.
            </span>
          )}
          {fieldErrors.password && (
            <span id="password-error" className="field-error" role="alert">
              {fieldErrors.password}
            </span>
          )}
        </label>
        <button className="submit-button" type="submit">{isCreatingAccount ? 'Sign up' : 'Sign in'}</button>
        {message && <p className="form-message" role="status">{message}</p>}
      </form>
      <div className="card-footer">
        <p>{isCreatingAccount ? 'Already have an account?' : 'New to AI Travel Planner?'}{' '}
          <button
            type="button"
            className="text-button"
            onClick={() => {
              setMessage('')
              navigate(isCreatingAccount ? '/sign-in' : '/sign-up')
            }}
          >
            {isCreatingAccount ? 'Sign in' : 'Create an account'}
          </button>
        </p>
        <small>
          {isCreatingAccount
            ? 'Interface prototype only — does not create real accounts or sessions.'
            : authPrototypeDisclaimer}
        </small>
      </div>
    </div>
  )
}
