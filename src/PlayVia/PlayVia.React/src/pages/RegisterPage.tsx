import { AuthPageFrame } from '../components/Common/AuthPageFrame'
import { RegistrationForm } from '../components/Register/RegistrationForm'

export function RegisterPage() {
  return (
    <AuthPageFrame
      title="Join PlayVia"
      description="Create an account to launch and manage your game servers."
    >
      <RegistrationForm />
    </AuthPageFrame>
  )
}
