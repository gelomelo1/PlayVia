import { Link } from 'react-router'
import { AuthPageFrame } from '../components/Common/AuthPageFrame'
import { LoginForm } from '../components/Login/LoginForm'

export function LoginPage() {
  return (
    <AuthPageFrame
      title="Welcome back"
      description="Log in to manage your PlayVia game servers."
    >
      <LoginForm />
      <p className="mt-5 text-center text-xs text-muted-foreground">
        By continuing, you agree to use PlayVia responsibly.{' '}
        <Link
          to="/support"
          className="text-secondary-foreground hover:text-accent"
        >
          Need help?
        </Link>
      </p>
    </AuthPageFrame>
  )
}
