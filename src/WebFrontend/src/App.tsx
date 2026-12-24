import { BrowserRouter, Navigate, Outlet, Route, Routes, useLocation } from 'react-router-dom'
import { AuthProvider } from './contexts/AuthContext'
import { useAuth } from './contexts/useAuth'
import { PrototypeStateProvider } from './contexts/PrototypeStateContext'
import { ProfilePage } from './pages/ProfilePage'
import { MyPlacesPage } from './pages/MyPlacesPage'
import { SignInPage } from './pages/SignInPage'
import { SignUpPage } from './pages/SignUpPage'
import { PlacesPage } from './pages/PlacesPage'
import { PlaceDetailPage } from './pages/PlaceDetailPage'
import { GroupsPage } from './pages/GroupsPage'
import { GroupDetailPage } from './pages/GroupDetailPage'
import { GroupInvitationPage } from './pages/GroupInvitationPage'
import { AIPlanningPage } from './pages/AIPlanningPage'
import { ManualPlanningPage } from './pages/ManualPlanningPage'
import { PlanEntryPage } from './pages/PlanEntryPage'
import { ReviewPlanPage } from './pages/ReviewPlanPage'
import { MyPlansPage } from './pages/MyPlansPage'
import { SharedScheduleEditor } from './pages/SharedScheduleEditor'
import { FeedPage } from './pages/FeedPage'
import { PromotionsPage } from './pages/PromotionsPage'
import { CompanionsPage } from './pages/CompanionsPage'
import './App.css'
import './pages/groups.css'

function App() {
  return (
    <BrowserRouter>
      <AuthProvider>
        <PrototypeStateProvider>
          <Routes>
            <Route path="/" element={<Navigate to="/places" replace />} />
            <Route path="/places" element={<PlacesPage />} />
            <Route path="/places/:placeId" element={<PlaceDetailPage />} />
            <Route path="/group-invitations" element={<GroupInvitationPage />} />
            <Route element={<GuestRoutes />}>
              <Route path="/sign-in" element={<SignInPage />} />
              <Route path="/sign-up" element={<SignUpPage />} />
            </Route>
            <Route element={<ProtectedRoutes />}>
              <Route path="/profile" element={<ProfilePage />} />
              <Route path="/my-places" element={<MyPlacesPage />} />
              <Route path="/feed" element={<FeedPage />} />
              <Route path="/companions" element={<CompanionsPage />} />
              <Route path="/promotions" element={<PromotionsPage />} />
              <Route path="/groups" element={<GroupsPage />} />
              <Route path="/groups/:groupId" element={<GroupDetailPage />} />
              <Route path="/plan" element={<PlanEntryPage />} />
              <Route path="/plans" element={<MyPlansPage />} />
              <Route path="/plan/agent" element={<AIPlanningPage />} />
              <Route path="/plan/:runId" element={<AIPlanningPage />} />
              <Route path="/plan/:runId/review" element={<ReviewPlanPage />} />
              <Route path="/plan/manual" element={<ManualPlanningPage />} />
              <Route path="/plan/manual/:scheduleId" element={<ManualPlanningPage />} />
              <Route path="/plan/shared/:scheduleId" element={<SharedScheduleEditor />} />
              <Route path="/manual-plan" element={<Navigate to="/plan" replace />} />
            </Route>
            <Route path="*" element={<Navigate to="/" replace />} />
          </Routes>
        </PrototypeStateProvider>
      </AuthProvider>
    </BrowserRouter>
  )
}

function GuestRoutes() {
  const { status } = useAuth()
  return status === 'authenticated'
    ? <Navigate to="/profile" replace />
    : <Outlet />
}

function ProtectedRoutes() {
  const { error, refreshSession, status } = useAuth()
  const location = useLocation()

  if (status === 'loading') {
    return <main className="auth-card" aria-live="polite">Checking your session…</main>
  }

  if (status === 'error') {
    return (
      <main className="auth-card" role="alert">
        <h1>Could not verify your session</h1>
        <p>{error}</p>
        <button className="submit-button" type="button" onClick={() => void refreshSession()}>
          Try again
        </button>
      </main>
    )
  }

  return status === 'authenticated'
    ? <Outlet />
    : <Navigate to="/sign-in" replace state={{ from: location }} />
}

export default App
