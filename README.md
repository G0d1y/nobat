# Nobat

[![Tests](https://github.com/G0d1y/nobat/actions/workflows/tests.yml/badge.svg)](https://github.com/G0d1y/nobat/actions/workflows/tests.yml)

Online booking for a small salon. Customers see the free times on their phone and book by themselves. Staff see their day, live. No time can ever be booked twice. The pages are in Persian, with the Iranian calendar.

<img src="docs/panel.jpg" alt="The day view for the salon owner on a phone" width="280">

## What it does

**Customers** pick a service, a person and a time, confirm their phone number with an SMS code, and get a link to see or cancel the booking. No account needed.

**Staff** see their own day. New bookings appear without a refresh, and no-shows can be marked.

**Owners** also see everybody's day and a monthly report, and manage services, staff and working hours.

Every customer gets one SMS reminder, 24 hours before (or 2 hours, for a late booking).

## Run it

You need [.NET 10](https://dotnet.microsoft.com/download), [Node.js](https://nodejs.org) and SQL Server LocalDB (Windows).

```bash
cd web && npm install && npm run build && cd ..
dotnet run --project src/Nobat
```

- Customer page: http://localhost:5056/demo
- Panel: http://localhost:5056/panel (owner `mina`, staff `negar`, password `demo1234`)
- SMS codes are printed in the console.

With Docker: copy `.env.example` to `.env`, fill it in, run `docker compose up` and open http://localhost:8080/demo.

## Decisions

- **The database prevents double bookings, not the page.** An appointment holds one row per 15 minutes in `BookedSlots`, with *staff + time* as its primary key. If ten people press the button at the same moment, the database accepts one.
- **Times are stored in UTC.** Only `Calendar.cs` knows about Iran's clock and calendar.
- **A business sees only its own data.** The business comes from the login cookie, never from the request.
- **A reminder is claimed before it is sent,** so two servers never send it twice. If the SMS service is down it goes back in the queue.
- **The live update carries no data.** It only says "something changed". The page then asks the API, which checks permissions as always.
- **The price is copied into the appointment,** so changing a price does not change old reports.

## Tests

```bash
dotnet test
```

They run the real app on a throwaway database: ten simultaneous bookings, overlaps, working hours, cancelling, roles, separation between businesses, reminders and the monthly report.

## Before real use

- Write one class that implements `ISmsSender` for your SMS provider and register it in `Program.cs`.
- Behind a proxy, set up forwarded headers. Otherwise all visitors share one rate limit.
- Keep the ASP.NET data protection keys on a volume, or everybody has to log in again after a new release.

Not included: online payment, several branches, medical records.

Built with the help of AI (Claude Code).

Licence: [MIT](LICENSE).
