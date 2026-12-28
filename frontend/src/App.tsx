import { Route, Routes } from 'react-router-dom'
import { HomeRedirect, RequireAuth, RequireRole } from '@/components/guards'
import { SessionExpiry } from '@/components/SessionExpiry'
import { AiSettingsPage } from '@/features/admin/AiSettingsPage'
import { LoginPage } from '@/features/auth/LoginPage'
import { DoctorHome } from '@/features/doctor/DoctorHome'
import { EditPatientPage } from '@/features/patients/EditPatientPage'
import { NewPatientPage } from '@/features/patients/NewPatientPage'
import { PatientPage } from '@/features/patients/PatientPage'
import { PatientsPage } from '@/features/patients/PatientsPage'
import { VisitPage } from '@/features/visits/VisitPage'

export default function App() {
  return (
    <>
      <SessionExpiry />
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route element={<RequireAuth />}>
          <Route element={<RequireRole role="Doctor" />}>
            <Route path="/" element={<DoctorHome />} />
            <Route path="/patients" element={<PatientsPage />} />
            <Route path="/patients/new" element={<NewPatientPage />} />
            <Route path="/patients/:id" element={<PatientPage />} />
            <Route path="/patients/:id/edit" element={<EditPatientPage />} />
            <Route path="/visits/:id" element={<VisitPage />} />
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
