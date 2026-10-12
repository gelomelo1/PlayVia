import { IntroductionSection } from '../components/Games/IntroductionSection'
import { LibrarySection } from '../components/Games/LibrarySection'

export function GamesPage() {
  return (
    <div className="flex-1 max-w-screen-2xl mx-auto w-full px-4 sm:px-6 py-6">
      <IntroductionSection />
      <LibrarySection />
    </div>
  )
}
