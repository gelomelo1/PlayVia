import { AuthPageFrame } from '../components/Common/AuthPageFrame'
import { RegistrationForm } from '../components/Register/RegistrationForm'

export function RegisterPage() {
  return (
    <AuthPageFrame
      title="Join PlayVia"
      description="Start with your email address. You will choose a public display name and password after verification."
    >
      <RegistrationForm />
    </AuthPageFrame>
  )
}
