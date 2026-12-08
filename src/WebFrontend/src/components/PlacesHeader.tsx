import { Link } from 'react-router-dom'

type PlacesHeaderProps = {
  isDetail?: boolean
}

export function PlacesHeader({ isDetail = false }: PlacesHeaderProps) {
  return (
    <header className="places-site-header">
      <div className="places-site-header-inner">
        <div className="places-header-top">
          <Link className="places-brand" to="/places">
            <span className="places-brand-mark" aria-hidden="true">
              <span className="material-symbols-outlined">explore</span>
            </span>
            <span className="places-brand-title">AI Travel Planner</span>
            {isDetail && <span className="places-detail-tag">Place Details</span>}
          </Link>

          <div className="places-header-actions">
            <span className="places-currency-label">VND · HCMC (UTC+7)</span>
            <div className="places-auth-links">
              <Link to="/sign-up">Register</Link>
              <Link to="/sign-in">Sign in</Link>
            </div>
          </div>
        </div>

        <nav className="places-primary-nav" aria-label="Primary navigation">
          <Link className="is-active" to="/places" aria-current="page">
            <span className="material-symbols-outlined" aria-hidden="true">explore</span>
            Places
          </Link>
          <Link to="/profile">
            <span className="material-symbols-outlined" aria-hidden="true">person</span>
            Profile
          </Link>
          <Link to="/my-places">
            <span className="material-symbols-outlined" aria-hidden="true">bookmark</span>
            My places
          </Link>
        </nav>
      </div>
    </header>
  )
}
