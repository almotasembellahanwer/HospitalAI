import { Route, Routes } from 'react-router-dom'
import { HomeRedirect, RequireAuth, RequireRole } from '@/components/guards'
import { SessionExpiry } from '@/components/SessionExpiry'
import { AiSettingsPage } from '@/features/admin/AiSettingsPage'
import { LoginPage } from '@/features/auth/LoginPage'
import { DoctorHome, PatientsPlaceholder } from '@/features/doctor/DoctorHome'

export default function App() {
  return (
    <>
      <SessionExpiry />
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route element={<RequireAuth />}>
          <Route element={<RequireRole role="Doctor" />}>
            <Route path="/" element={<DoctorHome />} />
            <Route path="/patients" element={<PatientsPlaceholder />} />
          </Route>
          <Route element={<RequireRole role="Admin" />}>
            <Route path="/admin/ai-settings" element={<AiSettingsPage />} />
          </Route>
          <Route path="*" element={<HomeRedirect />} />
        </Route>
      </Routes>
    </>
  )
}
