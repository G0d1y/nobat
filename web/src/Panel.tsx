import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { useEffect, useState } from 'react'
import { api, useApi } from './api'
import { day, fa, faDigits, latin, months, thisMonth, time, toman, weekdays } from './dates'
import { ChevronLeft, ChevronRight, Plus, X } from 'lucide-react'
import { Button, Card, Field, Page, Problem, useAction } from './ui'

interface Me { name: string; owner: boolean; business: string; slug: string }

export function Panel() {
  const { data: me, error, reload } = useApi<Me>('/panel/me')
  const [tab, setTab] = useState<'day' | 'report' | 'settings'>('day')
  if (error?.status === 401) return <Enter onDone={reload} />
  if (error) return <Page title="پنل"><Problem text={error.message} /></Page>
  if (!me) return <Page title="پنل"><p>در حال آماده شدن...</p></Page>
  const tabs = { day: 'برنامه‌ی روز', ...(me.owner && { report: 'گزارش ماه', settings: 'تنظیمات' }) }
  return (
    <Page title={me.business}>
      <nav className="flex items-center gap-1 border-b border-line">
        {(Object.entries(tabs) as [typeof tab, string][]).map(([key, label]) => (
          <button key={key} type="button" aria-current={tab === key ? 'page' : undefined} onClick={() => setTab(key)}
            className="-mb-px min-h-11 border-b-2 border-transparent px-2 text-soft hover:text-ink aria-[current]:border-plum aria-[current]:font-medium aria-[current]:text-ink">{label}</button>
        ))}
        <button type="button" className="ms-auto min-h-11 px-2 text-soft hover:text-ink" onClick={() => api('/account/logout', 'POST').then(reload)}>خروج</button>
      </nav>
      {tab === 'day' && <Day me={me} />}
      {tab === 'report' && <Report />}
      {tab === 'settings' && <Settings slug={me.slug} />}
    </Page>
  )
}

function Enter({ onDone }: { onDone: () => void }) {
  const [isNew, setNew] = useState(false)
  const { busy, error, run } = useAction()
  return (
    <Page title={isNew ? 'ساخت کسب‌وکار' : 'ورود به پنل'}>
      <Card>
        <form className="grid gap-3" onSubmit={e => {
          e.preventDefault()
          const form = Object.fromEntries(new FormData(e.currentTarget))
          run(async () => { await api(isNew ? '/account/register' : '/account/login', 'POST', form); onDone() })
        }}>
          {isNew && <Field label="نام کسب‌وکار" name="businessName" maxLength={80} />}
          {isNew && <Field label="آدرس صفحه‌ی رزرو (انگلیسی)" name="slug" dir="ltr" pattern="[a-z0-9\-]{3,40}" placeholder="my-salon" />}
          {isNew && <Field label="نام خودت" name="name" maxLength={60} autoComplete="name" />}
          <Field label="نام کاربری" name="username" dir="ltr" autoComplete="username" />
          <Field label="رمز" name="password" type="password" dir="ltr" minLength={8} autoComplete={isNew ? 'new-password' : 'current-password'} />
          <Problem text={error} />
          <Button main type="submit" disabled={busy}>{isNew ? 'بساز' : 'ورود'}</Button>
        </form>
        <Button onClick={() => setNew(!isNew)}>{isNew ? 'حساب دارم' : 'کسب‌وکار جدید'}</Button>
      </Card>
    </Page>
  )
}

interface Visit {
  id: number; customerName: string; phone: string; startUtc: string; endUtc: string
  status: 'Booked' | 'NoShow'; service: string; staff: string
}

function Day({ me }: { me: Me }) {
  const [ahead, setAhead] = useState(0)
  const { iso, text } = day(ahead)
  const { data, error, reload } = useApi<Visit[]>(`/panel/day?date=${iso}`)
  const { busy, error: problem, run } = useAction()

  // The server says "something changed" and the page asks again. After a lost connection it asks once more.
  useEffect(() => {
    const hub = new HubConnectionBuilder().withUrl('/hub/panel').withAutomaticReconnect().configureLogging(LogLevel.None).build()
    hub.on('changed', reload)
    hub.onreconnected(reload)
    const started = hub.start().catch(() => {})
    return () => { started.then(() => hub.stop()) }
  }, [reload])

  const change = (visit: Visit, action: 'cancel' | 'no-show', question: string) =>
    confirm(question) && run(async () => { await api(`/panel/appointments/${visit.id}/${action}`, 'POST'); reload() })

  const now = new Date()
  return (
    <section className="grid gap-5">
      <Steps title={text} before="روز قبل" after="روز بعد" onStep={step => setAhead(ahead + step)} />
      <Problem text={error?.message ?? problem} />
      {data?.length === 0 && <p className="rounded-2xl bg-dent px-5 py-10 text-center text-soft">نوبتی برای این روز نیست</p>}
      <ol className="grid gap-2">
        {data?.map(v => {
          const past = new Date(v.endUtc) < now, inside = !past && new Date(v.startUtc) <= now
          return (
            <li key={v.id} className="grid grid-cols-[52px_1fr] gap-3">
              <div className={`pt-4 text-[15px]/6 ${past ? 'text-soft' : ''}`}>
                <p className="font-semibold">{time(v.startUtc)}</p>
                <p className="text-soft">{time(v.endUtc)}</p>
              </div>
              <div className={`grid gap-3 rounded-2xl border p-4 ${inside ? 'border-plum bg-blush' : past ? 'border-line' : 'border-line bg-paper'}`}>
                <div className="flex flex-wrap items-baseline justify-between gap-x-3">
                  <strong className="font-semibold"><bdi>{v.customerName}</bdi></strong>
                  <a href={`tel:${v.phone}`} dir="ltr" className="-my-2 py-2 text-plum">{faDigits(v.phone)}</a>
                </div>
                <div className="flex min-h-10 flex-wrap items-center gap-2">
                  <span className="text-soft">{v.service}{me.owner && ` با ${v.staff}`}</span>
                  {v.status === 'NoShow' ? <span className="ms-auto text-bad">نیامد</span> : (
                    <span className="ms-auto flex gap-2">
                      {new Date(v.startUtc) < now && <Button small disabled={busy} onClick={() => change(v, 'no-show', 'مشتری نیامد؟')}>نیامد</Button>}
                      <Button small disabled={busy} onClick={() => change(v, 'cancel', `نوبت ${v.customerName} لغو شود؟`)}>لغو</Button>
                    </span>
                  )}
                </div>
              </div>
            </li>
          )
        })}
      </ol>
    </section>
  )
}

function Steps({ title, before, after, onStep }: { title: string; before: string; after: string; onStep: (step: 1 | -1) => void }) {
  return (
    <div className="flex items-center justify-between gap-2">
      <Button small aria-label={before} onClick={() => onStep(-1)}><ChevronRight size={18} strokeWidth={1.5} /></Button>
      <h2 className="text-lg font-semibold">{title}</h2>
      <Button small aria-label={after} onClick={() => onStep(1)}><ChevronLeft size={18} strokeWidth={1.5} /></Button>
    </div>
  )
}

function Report() {
  const now = thisMonth()
  const [month, setMonth] = useState(now.year * 12 + now.month - 1)
  const year = Math.floor(month / 12)
  const { data, error } = useApi<{ staff: string; done: number; upcoming: number; noShow: number; cancelled: number; income: number }[]>(
    `/panel/report?year=${year}&month=${(month % 12) + 1}`)
  const total = (key: 'done' | 'upcoming' | 'noShow' | 'income') => (data ?? []).reduce((sum, r) => sum + r[key], 0)
  const most = Math.max(1, ...(data ?? []).map(r => r.income))
  return (
    <section className="grid gap-5">
      <Steps title={`${months[month % 12]} ${faDigits(String(year))}`} before="ماه قبل" after="ماه بعد" onStep={step => setMonth(month + step)} />
      <Problem text={error?.message} />
      {data?.length === 0 && <p className="rounded-2xl bg-dent px-5 py-10 text-center text-soft">این ماه نوبتی ندارد</p>}
      {!!data?.length && (
        <>
          <Card>
            <div>
              <p className="text-soft">درآمد ماه</p>
              <p className="text-[32px]/[1.4] font-semibold text-plum">{toman(total('income'))}</p>
            </div>
            <dl className="grid grid-cols-3 gap-3 border-t border-line pt-4">
              {([['انجام‌شده', total('done')], ['در پیش', total('upcoming')], ['نیامده', total('noShow')]] as const).map(([label, n]) => (
                <div key={label}><dt className="text-[15px] text-soft">{label}</dt><dd className="text-xl font-semibold">{fa(n)}</dd></div>
              ))}
            </dl>
          </Card>
          <ul className="grid gap-5">{data.map(r => (
            <li key={r.staff} className="grid gap-2">
              <div className="flex items-baseline justify-between gap-3"><strong className="font-semibold">{r.staff}</strong><span>{toman(r.income)}</span></div>
              <div aria-hidden className="h-2 rounded-full bg-dent"><div className="h-full rounded-full bg-plum" style={{ width: `${r.income / most * 100}%` }} /></div>
              <p className="text-[15px] text-soft">{fa(r.done)} انجام‌شده، {fa(r.upcoming)} در پیش، {fa(r.noShow)} نیامده، {fa(r.cancelled)} لغو</p>
            </li>
          ))}</ul>
        </>
      )}
    </section>
  )
}

interface Hour { day: string; start: string; end: string }
interface Person { id: number; name: string; username: string; hours: Hour[] }

function Settings({ slug }: { slug: string }) {
  const { data, error, reload } = useApi<{ services: { id: number; name: string; minutes: number; price: number }[]; staff: Person[] }>('/panel/settings')
  const { busy, error: problem, run } = useAction()
  const submit = (path: string, shape: (form: Record<string, string>) => object) => (e: React.FormEvent<HTMLFormElement>) => {
    e.preventDefault()
    const form = e.currentTarget
    run(async () => { await api(path, 'POST', shape(Object.fromEntries(new FormData(form)) as Record<string, string>)); form.reset(); reload() })
  }
  if (!data) return <Problem text={error?.message} />
  return (
    <>
      <Problem text={problem} />
      <Card title="صفحه‌ی رزرو مشتری‌ها"><a className="text-right text-plum underline" dir="ltr" href={`/${slug}`}>{location.origin}/{slug}</a></Card>
      <Card title="خدمات">
        {data.services.map(s => (
          <div key={s.id} className="flex items-center justify-between gap-2">
            <span>{s.name}<span className="block text-[15px] text-soft">{fa(s.minutes)} دقیقه، {toman(s.price)}</span></span>
            <Button small disabled={busy} onClick={() => confirm(`«${s.name}» حذف شود؟`) && run(async () => { await api(`/panel/services/${s.id}`, 'DELETE'); reload() })}>حذف</Button>
          </div>
        ))}
        <form className="grid gap-3 border-t border-line pt-4" onSubmit={submit('/panel/services', f => ({ name: f.name, minutes: +f.minutes, price: +latin(f.price) }))}>
          <Field label="نام خدمت" name="name" maxLength={60} />
          <Field label="مدت (دقیقه)" name="minutes" type="number" min={15} max={480} step={15} defaultValue={30} />
          <Field label="قیمت (تومان)" name="price" inputMode="numeric" pattern="[0-9۰-۹]+" />
          <Button type="submit" disabled={busy}>اضافه کردن خدمت</Button>
        </form>
      </Card>
      {data.staff.map(p => <Hours key={p.id} person={p} onSaved={reload} />)}
      <Card title="همکار جدید">
        <form className="grid gap-3" onSubmit={submit('/panel/staff', f => f)}>
          <Field label="نام" name="name" maxLength={60} />
          <Field label="نام کاربری" name="username" dir="ltr" autoComplete="off" />
          <Field label="رمز" name="password" type="password" dir="ltr" minLength={8} autoComplete="new-password" />
          <Button type="submit" disabled={busy}>اضافه کردن همکار</Button>
        </form>
      </Card>
    </>
  )
}

function Hours({ person, onSaved }: { person: Person; onSaved: () => void }) {
  const [hours, setHours] = useState(person.hours)
  const [saved, setSaved] = useState(false)
  const { busy, error, run } = useAction()
  const change = (next: Hour[]) => { setHours(next); setSaved(false) }
  const input = 'min-h-10 rounded-[10px] border border-edge bg-paper px-2'
  return (
    <Card title={`ساعت کار ${person.name}`}>
      {weekdays.map(([key, label]) => (
        <div key={key} className="flex flex-wrap items-center gap-2 border-b border-line pb-3 last-of-type:border-0">
          <span className="w-20">{label}</span>
          {hours.map((h, i) => h.day === key && (
            <span key={i} className="flex items-center gap-1" dir="ltr">
              <input aria-label={`شروع ${label}`} type="time" step={900} className={input} value={h.start.slice(0, 5)}
                onChange={e => change(hours.with(i, { ...h, start: e.target.value + ':00' }))} />
              <input aria-label={`پایان ${label}`} type="time" step={900} className={input} value={h.end.slice(0, 5)}
                onChange={e => change(hours.with(i, { ...h, end: e.target.value + ':00' }))} />
              <Button aria-label={`حذف بازه‌ی ${label}`} small onClick={() => change(hours.toSpliced(i, 1))}><X size={16} strokeWidth={1.5} /></Button>
            </span>
          ))}
          <Button aria-label={`بازه‌ی جدید برای ${label}`} onClick={() => change([...hours, { day: key, start: '09:00:00', end: '13:00:00' }])} small className="ms-auto"><Plus size={16} strokeWidth={1.5} /></Button>
        </div>
      ))}
      <Problem text={error} />
      <Button main disabled={busy} onClick={() => run(async () => { await api(`/panel/staff/${person.id}/hours`, 'PUT', hours); setSaved(true); onSaved() })}>
        {saved ? 'ذخیره شد' : 'ذخیره‌ی ساعت‌ها'}
      </Button>
    </Card>
  )
}
