FROM node:24.22.1-bookworm-slim AS web
WORKDIR /build
COPY src/croledger-web/package.json src/croledger-web/package-lock.json ./
RUN npm ci --no-fund
COPY src/croledger-web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble AS build
WORKDIR /build
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/CroLedger.Domain/*.csproj src/CroLedger.Domain/packages.lock.json src/CroLedger.Domain/
COPY src/CroLedger.Application/*.csproj src/CroLedger.Application/packages.lock.json src/CroLedger.Application/
COPY src/CroLedger.Infrastructure/*.csproj src/CroLedger.Infrastructure/packages.lock.json src/CroLedger.Infrastructure/
COPY src/CroLedger.Api/*.csproj src/CroLedger.Api/packages.lock.json src/CroLedger.Api/
RUN dotnet restore src/CroLedger.Api --locked-mode
COPY src/CroLedger.Domain/ src/CroLedger.Domain/
COPY src/CroLedger.Application/ src/CroLedger.Application/
COPY src/CroLedger.Infrastructure/ src/CroLedger.Infrastructure/
COPY src/CroLedger.Api/ src/CroLedger.Api/
RUN dotnet publish src/CroLedger.Api -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-noble
WORKDIR /app
RUN install -d -o app -g app /var/lib/croledger/state
COPY --from=build /app/ ./
COPY --from=web /build/dist/croledger-web/browser/ ./wwwroot/
COPY LICENSE /usr/share/licenses/croledger/LICENSE
ENV ASPNETCORE_HTTP_PORTS=8080 CroLedger__StatePath=/var/lib/croledger/state
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "CroLedger.Api.dll"]
