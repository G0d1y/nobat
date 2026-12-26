import { useState } from 'react'
import { api, useApi } from './api'
import { day, fa, latin, longDay, shortDay, time, toman } from './dates'
import { Button, Card, Choice, Field, Page, Problem, useAction } from './ui'

interface Salon {
  name: string
  services: { id: number; name: string; minutes: number; price: number }[]
  staff: { id: number; name: string }[]
}

const days = Array.from({ length: 14 }, (_, i) => day(i))

export function Book({ slug }: { slug: string }) {
  const { data: salon, error } = useApi<Salon>(`/b/${slug}`)
  const [serviceId, setService] = useState<number>()
  const [staffId, setStaff] = useState<number>()
  const [date, setDate] = useState(days[0].iso)
  const [start, setStart] = useState<string>()
  const ready = serviceId !== undefined && staffId !== undefined
  const times = useApi<string[]>(ready ? `/b/${slug}/times?serviceId=${serviceId}&staffId=${staffId}&date=${date}` : null)

  if (error) return <Page title="نوبت"><Problem text={error.status === 404 ? 'چنین صفحه‌ای پیدا نشد' : error.message} /></Page>
  if (!salon) return <Page title="نوبت"><p>در حال آماده شدن...</p></Page>

  const pick = <T,>(set: (value: T) => void) => (value: T) => { set(value); setStart(undefined) }
  return (
    <Page title={salon.name} note="نوبتت را خودت انتخاب کن">
      <Card title="چه خدمتی؟">
        {salon.services.length === 0 && <p className="text-soft">هنوز خدمتی ثبت نشده است.</p>}
        <div className="grid gap-2">
          {salon.services.map(s => (
            <Choice key={s.id} on={s.id === serviceId} onClick={() => pick(setService)(s.id)} className="flex flex-wrap items-baseline justify-between gap-x-3 px-4 py-3 text-start">
              <span className="font-medium">{s.name}</span>
              <span className={`text-[15px] ${s.id === serviceId ? '' : 'text-soft'}`}>{fa(s.minutes)} دقیقه، {toman(s.price)}</span>
            </Choice>
          ))}
        </div>
      </Card>
      <Card title="پیش چه کسی؟">
        <div className="flex flex-wrap gap-2">
          {salon.staff.map(s => <Choice key={s.id} on={s.id === staffId} onClick={() => pick(setStaff)(s.id)} className="px-5">{s.name}</Choice>)}
        </div>
      </Card>
      {ready && (
        <Card title="چه وقتی؟">
          <div className="-mx-5 flex snap-x scroll-px-5 gap-2 overflow-x-auto px-5 pb-2">
            {days.map((d, i) => {
              const { week, date: number, month } = shortDay(d.at)
              return (
                <Choice key={d.iso} on={d.iso === date} aria-label={d.text} onClick={() => pick(setDate)(d.iso)} className="grid w-[76px] shrink-0 snap-start justify-items-center py-2">
                  <span className="text-[13px]">{i === 0 ? 'امروز' : i === 1 ? 'فردا' : week}</span>
                  <span className="text-xl/7 font-semibold">{number}</span>
                  <span className="text-[13px]">{month}</span>
                </Choice>
              )
            })}
          </div>
          <Problem text={times.error?.message} />
          {times.data?.length === 0 && <p className="text-soft">این روز ساعت خالی ندارد؛ یک روز دیگر را ببین.</p>}
          <div className="grid grid-cols-4 gap-2">
            {times.data?.map(t => <Choice key={t} on={t === start} onClick={() => setStart(t)} className="px-1">{time(t)}</Choice>)}
          </div>
        </Card>
      )}
      {ready && start && (
        <Confirm slug={slug} booking={{ serviceId, staffId, start }} onTaken={() => { setStart(undefined); times.reload() }} />
      )}
    </Page>
  )
}

function Confirm({ slug, booking, onTaken }: {
  slug: string; booking: { serviceId: number; staffId: number; start: string }; onTaken: () => void
}) {
  const [name, setName] = useState('')
  const [phone, setPhone] = useState('')
  const [code, setCode] = useState('')
  const [sent, setSent] = useState(false)
  const { busy, error, run } = useAction()

  const sendCode = () => run(async () => {
    await api(`/b/${slug}/code`, 'POST', { phone: latin(phone) })
    setSent(true)
  })
  const book = () => run(async () => {
    try {
      const { key } = await api<{ key: string }>(`/b/${slug}/bookings`, 'POST', { ...booking, name, phone: latin(phone), code: latin(code) })
      location.assign(`/n/${key}`)
    } catch (e) {
      if (e instanceof Error && e.message.includes('خالی نیست')) setTimeout(onTaken, 2500)
      throw e
    }
  })

  return (
    <Card title={`${longDay(booking.start)}، ساعت ${time(booking.start)}`}>
      <form className="grid gap-3" onSubmit={e => { e.preventDefault(); sent ? book() : sendCode() }}>
        <Field label="نام" value={name} minLength={2} maxLength={60} autoComplete="name" onChange={e => setName(e.target.value)} />
        <Field label="شماره موبایل" value={phone} inputMode="tel" dir="ltr" autoComplete="tel" disabled={sent} onChange={e => setPhone(e.target.value)} />
        {sent && <Field label="کد پیامک‌شده" value={code} inputMode="numeric" dir="ltr" autoComplete="one-time-code" maxLength={6} autoFocus onChange={e => setCode(e.target.value)} />}
        <Problem text={error} />
        <Button main type="submit" disabled={busy}>{sent ? 'ثبت نوبت' : 'فرستادن کد'}</Button>
        {sent && <Button onClick={() => { setSent(false); setCode('') }}>شماره اشتباه بود</Button>}
      </form>
    </Card>
  )
}

export function MyBooking({ id }: { id: string }) {
  const { data, error, reload } = useApi<{
    business: string; cancelHours: number; service: string; staff: string; startUtc: string; status: 'Booked' | 'Cancelled' | 'NoShow'
  }>(`/bookings/${id}`)
  const cancel = useAction()
  if (error) return <Page title="نوبت"><Problem text={error.status === 404 ? 'این نوبت پیدا نشد' : error.message} /></Page>
  if (!data) return <Page title="نوبت"><p>در حال آماده شدن...</p></Page>
  const open = data.status === 'Booked'
  return (
    <Page title={data.business} note={open ? 'نوبتت ثبت شد. این صفحه را نگه دار.' : undefined}>
      <section className="ticket grid grid-rows-[1fr_auto] text-center">
        <div className={`grid gap-1 px-5 pt-8 pb-9 ${open ? '' : 'opacity-60'}`}>
          <p className="text-soft">{longDay(data.startUtc)}</p>
          <p className="text-[56px]/[1.2] font-semibold text-plum">{time(data.startUtc)}</p>
        </div>
        <p className="px-5 pt-5 pb-6">{open ? <>{data.service} با {data.staff}</> : data.status === 'Cancelled' ? 'این نوبت لغو شده است' : 'این نوبت گذشته است'}</p>
      </section>
      {open && (
        <div className="grid gap-3">
          <p className="text-soft">تا {fa(data.cancelHours)} ساعت قبل از نوبت می‌توانی لغوش کنی.</p>
          <Problem text={cancel.error} />
          <Button disabled={cancel.busy} onClick={() => confirm('نوبت لغو شود؟') && cancel.run(async () => { await api(`/bookings/${id}/cancel`, 'POST'); reload() })}>لغو نوبت</Button>
        </div>
      )}
    </Page>
  )
}
