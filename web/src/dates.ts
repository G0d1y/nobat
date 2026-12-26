const zone = { timeZone: 'Asia/Tehran' } as const
const number = new Intl.NumberFormat('fa-IR')
const isoDay = new Intl.DateTimeFormat('en-CA', { ...zone, year: 'numeric', month: '2-digit', day: '2-digit' })
const dayText = new Intl.DateTimeFormat('fa-IR-u-ca-persian', { ...zone, weekday: 'long', day: 'numeric', month: 'long' })
const timeText = new Intl.DateTimeFormat('fa-IR', { ...zone, hour: '2-digit', minute: '2-digit' })
const persian = new Intl.DateTimeFormat('en-US-u-ca-persian', { ...zone, year: 'numeric', month: 'numeric' })

export const fa = (n: number) => number.format(n)
/** For phone numbers and years, which get no separators. */
export const faDigits = (text: string) => text.replace(/\d/g, d => '۰۱۲۳۴۵۶۷۸۹'[+d])
export const toman = (n: number) => `${number.format(n)} تومان`
export const time = (utc: string) => timeText.format(new Date(utc))
export const longDay = (utc: string | Date) => dayText.format(new Date(utc))

/** Today plus some days in Iran, wherever the phone is. */
export function day(ahead: number) {
  const date = new Date(Date.now() + ahead * 86_400_000)
  return { iso: isoDay.format(date), text: longDay(date), at: date }
}

const shortText = new Intl.DateTimeFormat('fa-IR-u-ca-persian', { ...zone, weekday: 'long', day: 'numeric', month: 'short' })
export function shortDay(date: Date) {
  const parts = Object.fromEntries(shortText.formatToParts(date).map(p => [p.type, p.value]))
  return { week: parts.weekday, date: parts.day, month: parts.month }
}

export function thisMonth() {
  const parts = Object.fromEntries(persian.formatToParts(new Date()).map(p => [p.type, parseInt(p.value)]))
  return { year: parts.year, month: parts.month }
}

export const months = ['فروردین', 'اردیبهشت', 'خرداد', 'تیر', 'مرداد', 'شهریور', 'مهر', 'آبان', 'آذر', 'دی', 'بهمن', 'اسفند']
export const weekdays = [
  ['Saturday', 'شنبه'], ['Sunday', 'یکشنبه'], ['Monday', 'دوشنبه'], ['Tuesday', 'سه‌شنبه'],
  ['Wednesday', 'چهارشنبه'], ['Thursday', 'پنجشنبه'], ['Friday', 'جمعه'],
] as const

/** Phones with a Persian keyboard type ۰۹۱۲ instead of 0912. */
export const latin = (text: string) =>
  text.replace(/[۰-۹٠-٩]/g, d => String('۰۱۲۳۴۵۶۷۸۹'.indexOf(d) + 1 ? '۰۱۲۳۴۵۶۷۸۹'.indexOf(d) : '٠١٢٣٤٥٦٧٨٩'.indexOf(d))).trim()
