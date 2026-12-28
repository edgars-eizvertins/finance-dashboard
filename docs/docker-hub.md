# Finance dashboard

One page with the numbers behind interest rates and markets, readable on a phone:

- **Euribor** for 3, 6 and 12 months, daily and as monthly averages
- **Inflation** in the euro area and Latvia
- **ECB deposit rate**, **EUR/USD** and **Brent oil**
- **Your own watchlist** of funds or stocks
- **Coming dates**: ECB and Fed rate decisions, euro area inflation releases
- **What changed this week**, written by plain rules from the data

Every value has its date and source. If a source fails, the last value stays and is marked as stale.
Nothing is estimated. Information only: no buy or sell signals and no investment advice.

The image runs on x64 and arm64 (such as a 64-bit Raspberry Pi) under the same tag. It needs no API
keys and no separate database.

## Quick start

```bash
docker run -d --name finance-dashboard --restart unless-stopped \
  -p 127.0.0.1:8094:8080 \
  -v finance-dashboard-data:/data \
  eeizvertins/finance-dashboard:latest
```

Open <http://localhost:8094>. The first start loads ten years of history, which takes about a minute.
The page reloads by itself until it is ready.

## Docker Compose

Save this as `compose.yaml` and run `docker compose up -d`:

```yaml
services:
  finance-dashboard:
    image: eeizvertins/finance-dashboard:latest
    container_name: finance-dashboard
    restart: unless-stopped
    ports:
      - "127.0.0.1:8094:8080"
    volumes:
      - finance-dashboard-data:/data
      # Remove the # below once you have made your own watchlist.json.
      # - ./watchlist.json:/app/watchlist.json:ro
    read_only: true
    tmpfs:
      - /tmp
    cap_drop:
      - ALL
    security_opt:
      - "no-new-privileges:true"

volumes:
  finance-dashboard-data:
```

**To update**, run `docker compose pull` and then `docker compose up -d`. The data is kept. To choose
when to update, use a version tag such as `v0.1.0` instead of `latest`.

## Using it

- The buttons above the charts switch them between 1 week and 10 years.
- Point at a chart, or touch it, to read the values. "Show values" opens them as a table.
- The app checks its sources once a day at 07:00, and daily Euribor and EUR/USD about every 3 hours.
  A failed source is tried again every two hours. Reload an open page to see new data.

## Your own watchlist

The image comes with three example funds, which are not recommendations. To use your own, create
`watchlist.json` with [Yahoo Finance](https://finance.yahoo.com) symbols:

```json
{
  "Watchlist": {
    "Items": [
      { "Symbol": "VWCE.DE", "Name": "Vanguard FTSE All-World" },
      { "Symbol": "AAPL", "Name": "Apple" }
    ]
  }
}
```

Mount it at `/app/watchlist.json`, as in the Compose file above, and run
`docker compose up -d --force-recreate`.

## Settings

Set these as environment variables:

| Variable | Default | Meaning |
|---|---|---|
| `Dashboard__TimeZone` | `Europe/Riga` | Time zone for dates and update times |
| `Dashboard__DailyUpdateTime` | `07:00` | Daily update |
| `Dashboard__FrequentUpdateInterval` | `03:00:00` | Time between two reads of daily Euribor and EUR/USD |

The container listens on port 8080, keeps its data in `/data`, and answers `ok` on `/healthz`.

## Opening it from a phone or another computer

The examples only allow access from the computer that runs the container. To open the page from your
home network, replace `127.0.0.1` in the port setting with that computer's network address.

**The app has no login and uses plain HTTP.** Everyone on the network can then see the page and your
watchlist. Do not put it on the internet.

## Data sources

ECB Data Portal, Deutsche Bundesbank, Eurostat, the Federal Reserve, and Yahoo Finance (unofficial, so
it can stop working at any time). The data is for personal, non-commercial use. Euribor belongs to EMMI,
and commercial use needs a licence from them.

Source code: <https://github.com/edgars-eizvertins/finance-dashboard>
