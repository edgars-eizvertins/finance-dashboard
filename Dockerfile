# ---- Build stage ----
# Runs on the build machine's own architecture. The output is portable IL, so one native build
# serves both amd64 and arm64, and only the runtime stage below differs between them.
FROM --platform=${BUILDPLATFORM:-linux/amd64} mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src

COPY global.json Directory.Build.props ./
COPY src/FinanceDashboard/FinanceDashboard.csproj src/FinanceDashboard/
RUN dotnet restore src/FinanceDashboard/FinanceDashboard.csproj

COPY src/ src/
RUN dotnet publish src/FinanceDashboard/FinanceDashboard.csproj --no-restore --configuration Release --output /app \
    && mkdir /data \
    && apk add --no-cache tzdata

# ---- Runtime stage ----
# Only COPY here, never RUN: a RUN would need arm64 emulation on the laptop.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine
WORKDIR /app

# The Alpine image has no time zone data, which the exchange dates and the daily update need.
COPY --from=build /usr/share/zoneinfo /usr/share/zoneinfo
COPY --from=build /app ./
# A new volume takes its owner from this folder, so the app can write without being root.
COPY --from=build --chown=$APP_UID:$APP_UID /data /data

ENV ASPNETCORE_HTTP_PORTS=8080 \
    Dashboard__DatabasePath=/data/finance.db \
    DOTNET_gcServer=0 \
    DOTNET_EnableDiagnostics=0

USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "FinanceDashboard.dll"]
