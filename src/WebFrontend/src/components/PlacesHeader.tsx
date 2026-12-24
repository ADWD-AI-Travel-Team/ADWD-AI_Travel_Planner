import { Link, useLocation } from 'react-router-dom'
import { useAuth } from '../contexts/useAuth'
import { SignOutButton } from './SignOutButton'

type PlacesHeaderProps = {
  isDetail?: boolean
}

type NavItem = {
  to: string
  label: string
  match: (pathname: string) => boolean
}

const NAV_ITEMS: NavItem[] = [
  { to: '/places', label: 'Places', match: (pathname) => pathname.startsWith('/places') },
  { to: '/profile', label: 'Profile', match: (pathname) => pathname === '/profile' },
  { to: '/my-places', label: 'My places', match: (pathname) => pathname === '/my-places' },
  { to: '/feed', label: 'Moments', match: (pathname) => pathname === '/feed' },
  { to: '/companions', label: 'Companions', match: (pathname) => pathname === '/companions' },
  { to: '/promotions', label: 'Promotions', match: (pathname) => pathname === '/promotions' },
  { to: '/groups', label: 'Groups', match: (pathname) => pathname.startsWith('/groups') },
  { to: '/plan', label: 'Plan a trip', match: (pathname) => pathname === '/plan' || pathname.startsWith('/plan/agent') || pathname.startsWith('/plan/manual') },
  { to: '/plans', label: 'My plans', match: (pathname) => pathname.startsWith('/plans') || pathname.startsWith('/plan/shared') },
]

export function PlacesHeader({ isDetail = false }: PlacesHeaderProps) {
  const { pathname } = useLocation()
  const { status } = useAuth()
  const navItems = NAV_ITEMS

  return (
    <header className="profile-header">
      <div className="profile-header-inner">
        <div className="profile-header-top">
          <Link className="profile-brand" to="/places" aria-label="AI Travel Planner Places">
            <span className="profile-brand-mark" aria-hidden="true">
              <span className="material-symbols-outlined">explore</span>
            </span>
            <span className="profile-brand-name">AI Travel Planner</span>
            {isDetail && <span className="places-detail-tag">Place Details</span>}
          </Link>
          <div className="profile-header-tools">
            <span className="profile-locale">VND · HCMC (UTC+7)</span>
            {status === 'authenticated'
              ? <SignOutButton />
              : <Link className="profile-signout" to="/sign-in">Sign in</Link>}
          </div>
        </div>
        <nav className="profile-navigation" aria-label="Primary navigation">
          {navItems.map((item) => {
            const active = item.match(pathname)
            return (
              <Link
                key={item.to}
                className={active ? 'profile-nav-item profile-nav-item-active' : 'profile-nav-item'}
                to={item.to}
                aria-current={active ? 'page' : undefined}
              >
                {item.label}
              </Link>
            )
          })}
        </nav>
      </div>
    </header>
  )
}
