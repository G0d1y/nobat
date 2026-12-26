import { useId, useState, type ButtonHTMLAttributes, type InputHTMLAttributes, type ReactNode } from 'react'

export const control = 'min-h-11 w-full rounded-[10px] border border-edge bg-paper px-3'

export function Page({ title, note, children }: { title: string; note?: string; children: ReactNode }) {
  return (
    <main className="mx-auto grid max-w-lg gap-6 px-4 pt-10 pb-16">
      <header className="grid gap-1">
        <h1 className="text-[28px]/[1.4] font-semibold wrap-anywhere">{title}</h1>
        {note && <p className="text-soft">{note}</p>}
      </header>
      {children}
    </main>
  )
}

export function Card({ title, children }: { title?: string; children: ReactNode }) {
  return (
    <section className="grid gap-4 rounded-2xl border border-line bg-paper p-5">
      {title && <h2 className="text-lg font-semibold">{title}</h2>}
      {children}
    </section>
  )
}

export function Button({ main, small, ...props }: ButtonHTMLAttributes<HTMLButtonElement> & { main?: boolean; small?: boolean }) {
  const look = main ? 'bg-plum text-white font-medium hover:bg-plum-deep' : 'bg-dent hover:bg-blush'
  return <button type="button" {...props} className={`rounded-[10px] transition-[background-color,transform] active:scale-[.98] disabled:opacity-50 ${small ? 'min-h-10 px-3 text-[15px]' : 'min-h-11 px-4 py-2'} ${look} ${props.className ?? ''}`} />
}

export function Field({ label, ...props }: InputHTMLAttributes<HTMLInputElement> & { label: string }) {
  const id = useId()
  return (
    <div className="grid gap-1">
      <label htmlFor={id} className="text-[15px] text-soft">{label}</label>
      <input id={id} required {...props} className={`${control} ${props.dir === 'ltr' ? 'text-right' : ''}`} />
    </div>
  )
}

export function Choice({ on, children, className = '', ...props }: ButtonHTMLAttributes<HTMLButtonElement> & { on: boolean }) {
  return (
    <button type="button" aria-pressed={on} {...props}
      className={`min-h-11 rounded-[10px] px-3 py-2 transition-colors ${on ? 'bg-plum text-white' : 'bg-dent hover:bg-blush'} ${className}`}>
      {children}
    </button>
  )
}

export const Problem = ({ text }: { text?: string }) => <p role="alert" className="text-bad empty:hidden">{text}</p>

/** Runs one action at a time and keeps its error, so a double click sends one request. */
export function useAction() {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string>()
  async function run(action: () => Promise<unknown>) {
    if (busy) return
    setBusy(true)
    setError(undefined)
    try { await action() }
    catch (e) { setError(e instanceof Error ? e.message : String(e)) }
    finally { setBusy(false) }
  }
  return { busy, error, run }
}
