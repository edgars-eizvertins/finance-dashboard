# Finance dashboard

A personal, read-only finance page. One .NET 10 Blazor app with static server rendering, SQLite and a
daily background update. `README.md` covers running, configuration and deployment.

## Commands

- `dotnet run --project src/FinanceDashboard` opens <http://localhost:8094>
- `dotnet test` needs no network
- `docker build --platform linux/arm64 .` checks the Pi image
- `./scripts/publish-image.sh v0.1.0` publishes to Docker Hub (public). Only when the user asks, and
  always with a new version

## Layout (`src/FinanceDashboard`)

- `SeriesCatalog.cs`: every series, its source key and how old it may get
- `Sources/`: one class per source, each with a static `Parse` that the tests call
- `Updates/`: decides what is due and stores the result or the failure
- `Storage/DashboardStore.cs`: all SQL
- `Dashboard/`: freshness, weekly summary and chart geometry, all without I/O
- `Components/`, `wwwroot/`: the page, its CSS and the chart tooltip

## Rules

- **Never invent data.** A source that cannot be read throws. The stored value stays and is marked
  stale. A missing day stays missing.
- **Information only**: no buy or sell signals, no advice, and no guessed reasons for a move.
- **No personal financial figures in git**: no amounts, holdings or loan details.
- **Do not get around a site that refuses automatic requests.** Daily Euribor comes only from the
  Bundesbank API, never scraped from a website, and is for non-commercial use.
- Requests to Yahoo stay at one per symbol a day. Only `YahooSeriesSource` may know about Yahoo.
- No CDN, chart library or client framework. The charts are SVG from the server plus `chart.js`.
- The Dockerfile's runtime stage must not use `RUN`, so that arm64 builds without emulation.
- No login, so the default binding stays on localhost.

## Traps, each covered by a test

- Yahoo's `regularMarketPrice` for `BZ=F` can be the next contract while the closes are the old one.
- Yahoo's `gmtoffset` is only today's offset. Use the exchange's time zone.
- The ECB calendar leaves out "(Day 1)" or "(Day 2)" for some meetings. Go by the press conference.
- The Fed's October 2027 meeting is strategy only, without a rate decision.
- January's final inflation figure comes only in late February, so December's is not stale until then.

Not covered by a test: the ECB's older `ICP` inflation dataset still answers, but it ends in December
2025. Use `HICP`.
