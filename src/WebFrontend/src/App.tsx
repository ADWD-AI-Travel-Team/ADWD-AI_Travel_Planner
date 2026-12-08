import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom'
import { PrototypeStateProvider } from './contexts/PrototypeStateContext'
import { ProfilePage } from './pages/ProfilePage'
import { MyPlacesPage } from './pages/MyPlacesPage'
import { SignInPage } from './pages/SignInPage'
import { SignUpPage } from './pages/SignUpPage'
import { PlacesPage } from './pages/PlacesPage'
import { PlaceDetailPage } from './pages/PlaceDetailPage'
import './App.css'

function App() {
  return (
    <BrowserRouter>
      <PrototypeStateProvider>
        <Routes>
          <Route path="/" element={<Navigate to="/places" replace />} />
          <Route path="/places" element={<PlacesPage />} />
          <Route path="/places/:placeId" element={<PlaceDetailPage />} />
          <Route path="/sign-in" element={<SignInPage />} />
          <Route path="/sign-up" element={<SignUpPage />} />
          <Route path="/profile" element={<ProfilePage />} />
          <Route path="/my-places" element={<MyPlacesPage />} />
          <Route path="*" element={<Navigate to="/sign-in" replace />} />
        </Routes>
      </PrototypeStateProvider>
    </BrowserRouter>
  )
}

export default App
