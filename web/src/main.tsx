import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { Book, MyBooking } from './Book'
import { Panel } from './Panel'
import { Page } from './ui'
import './style.css'

// Three kinds of address do not need a router library.
function App() {
  const [first, second] = location.pathname.split('/').filter(Boolean)
  if (first === 'panel') return <Panel />
  if (first === 'n' && second) return <MyBooking id={second} />
  if (first) return <Book slug={first} />
  return (
    <Page title="نوبت">
      <p>نوبت‌دهی ساده برای سالن و کسب‌وکار کوچک: مشتری ساعت خالی را می‌بیند و خودش رزرو می‌کند.</p>
      <a href="/panel" className="rounded-[10px] bg-plum px-4 py-3 text-center font-medium text-white hover:bg-plum-deep">ورود یا ساخت کسب‌وکار</a>
    </Page>
  )
}

createRoot(document.getElementById('root')!).render(<StrictMode><App /></StrictMode>)
