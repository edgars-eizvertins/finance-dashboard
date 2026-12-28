# Finance dashboard

One page with the numbers I follow: Euribor, inflation, the ECB deposit rate, EUR/USD, Brent oil, a
watchlist of funds or stocks, and the coming central bank and inflation dates. It starts with a short "what
changed this week", made by plain rules from the stored data. The charts show one month, and buttons
switch them to any period from one week to ten years. Monthly figures always show at least a year.

Information only. It gives no buy or sell signals and no investment advice.

## Run it

With the .NET 10 SDK:

```bash
dotnet run --project src/FinanceDashboard
```

Or with Docker:

```bash
docker compose up -d --build
```

Both open at <http://localhost:8094>, so run one at a time. The first start loads ten years of
history, which takes about a minute because the ECB portal is slow.

Run the tests with `dotnet test`. They use saved sample answers and need no network.

## Data

| Data | Source | Notes |
|---|---|---|
| Euribor 3, 6 and 12 months, daily | Deutsche Bundesbank API | A day's rate appears on the next working day, usually at about 11:00 in Riga, sometimes later. |
| Euribor 3, 6 and 12 months, monthly averages | ECB Data Portal | A month appears early in the next one. |
| Inflation in the euro area and Latvia (HICP, yearly change) | ECB Data Portal | Monthly, from Eurostat. |
| ECB deposit rate | ECB Data Portal | Daily. |
| EUR/USD | ECB Data Portal | A day's rate normally appears the same day at about 17:00 in Riga. |
| Brent oil, watchlist | Yahoo Finance chart endpoint | Daily closes. **Unofficial**: it can break at any time. |
| ECB rate decisions | ECB meeting calendar | The day with the press conference. |
| Fed rate decisions | Fed FOMC calendar | The last day of each meeting. Strategy-only meetings are left out. |
| Euro area inflation dates | Eurostat release calendar | First estimate and final figure. |

- **Updates** run once a day at 07:00. Daily Euribor and EUR/USD are read about every 3 hours instead,
  because they are published during the day. A failed source is tried again every two hours. The page only
  reads the database, so opening it never calls a source.
- **Stale** means that the last update failed, that there was no update for three days, or that the
  newest value is older than expected. The last stored value stays on the page. Nothing is estimated
  or filled in, and days without a price stay missing.
- **Brent** is the nearest futures contract. When the source moves to the next contract, about once a
  month, the price can shift without a market move.
- **US inflation dates** are missing: the official BLS site refuses automatic requests.
- **Daily Euribor** belongs to EMMI. The Bundesbank publishes it with a delay for free, but commercial use
  needs a licence from EMMI, and the Bundesbank may stop publishing it. The monthly averages do not depend on it.
- The data is for personal use. Check the licences before showing it to anyone else.

## Configuration

**Watchlist**: edit [watchlist.json](src/FinanceDashboard/watchlist.json) and restart. `Symbol` is the
Yahoo Finance symbol, such as `VWCE.DE`. The three funds in it are examples, not recommendations.
Keep it to symbols and names: amounts and other personal figures do not belong in git.

**App settings** are in [appsettings.json](src/FinanceDashboard/appsettings.json). An environment
variable such as `Dashboard__DailyUpdateTime=06:30` overrides them.

| Setting | Default | Meaning |
|---|---|---|
| `DatabasePath` | `data/finance.db` | SQLite file. In Docker: `/data/finance.db`, on a volume. |
| `TimeZone` | `Europe/Riga` | Decides what "today" is and when the update runs. |
| `DailyUpdateTime` | `07:00` | Late enough for the US close of the day before. |
| `FrequentUpdateInterval` | `03:00:00` | Daily Euribor and EUR/USD: time between two reads, as hours:minutes:seconds. |

**Docker Compose** reads these from the environment or from a `.env` file beside `compose.yaml`:

| Variable | Default | Meaning |
|---|---|---|
| `BIND_ADDRESS` | `127.0.0.1` | Address that the page listens on. See below. |
| `PORT` | `8094` | Port on the host. |
| `IMAGE_TAG` | `v0.1.1` | Image version on Docker Hub. |
| `WATCHLIST` | `./src/FinanceDashboard/watchlist.json` | Watchlist file to mount. |

## Publish an image

The image is on Docker Hub as
[eeizvertins/finance-dashboard](https://hub.docker.com/r/eeizvertins/finance-dashboard), for x64 and
arm64 under the same tag. To publish a new version, commit, sign in with `docker login`, and run:

```bash
./scripts/publish-image.sh v0.1.0
```

It also moves `latest`, and refuses a version that already exists. Then raise `IMAGE_TAG` in
`compose.yaml` to match.

The description on Docker Hub is a copy of [docs/docker-hub.md](docs/docker-hub.md). Change both together.

## Deploy to a Raspberry Pi

The Pi pulls the image, so nothing is built there. Create the folder and copy two files:

```bash
ssh <user>@<pi> 'mkdir -p ~/docker/finance-dashboard'
```

```bash
scp compose.yaml src/FinanceDashboard/watchlist.json <user>@<pi>:~/docker/finance-dashboard/
```

On the Pi, create `~/docker/finance-dashboard/.env`:

```
IMAGE_TAG=v0.1.1
WATCHLIST=./watchlist.json
```

Then start it there:

```bash
docker compose up -d --no-build
```

To update, change `IMAGE_TAG` and run the same command again.

`docker compose down -v` deletes the stored history. Most of it is loaded again on the next start.

### Reading it from another device

By default only the Pi itself can open the page. An SSH tunnel is the safest way in, and needs no
change on the Pi. Then open <http://localhost:8094> on the laptop:

```bash
ssh -L 8094:localhost:8094 <user>@<pi>
```

### Opening it to the home network

Set `BIND_ADDRESS` in `.env` to the Pi's address on the home network, and restart. This is needed for
a phone. Know what it means first:

- The app has **no login** and uses plain HTTP. Everyone on the network, guests included, can see the
  page and the watchlist. Nobody can change anything through it.
- Ports published by Docker bypass `ufw` rules, so a firewall rule on the Pi may not limit it.
- **Never forward the port on the router** or give the app a public address. It is not built for that,
  and the data licences do not allow it.
