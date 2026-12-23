import { Link } from 'react-router-dom'
import { SignOutButton } from './SignOutButton'

export function GroupsHeader() {
  return (
    <header className="profile-header">
      <div className="profile-header-inner">
        <div className="profile-header-top">
          <Link className="profile-brand" to="/groups" aria-label="AI Travel Planner Groups">
            <span className="profile-brand-mark" aria-hidden="true">
              <span className="material-symbols-outlined">explore</span>
            </span>
            <span className="profile-brand-name">AI Travel Planner</span>
          </Link>
          <div className="profile-header-tools">
            <span className="profile-locale">VND · HCMC (UTC+7)</span>
            <SignOutButton />
          </div>
        </div>
        <nav className="profile-navigation" aria-label="Signed-in navigation">
          <Link className="profile-nav-item" to="/places">Places</Link>
          <Link className="profile-nav-item" to="/profile">Profile</Link>
          <Link className="profile-nav-item" to="/my-places">My places</Link>
          <Link className="profile-nav-item" to="/feed">Moments</Link>
          <Link className="profile-nav-item" to="/companions">Companions</Link>
          <Link className="profile-nav-item" to="/promotions">Promotions</Link>
          <Link className="profile-nav-item profile-nav-item-active" to="/groups" aria-current="page">
            Groups
          </Link>
          <Link className="profile-nav-item" to="/plan">Plan a trip</Link>
        </nav>
      </div>
    </header>
  )
}
