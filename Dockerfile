FROM node:24.22.1-bookworm-slim AS web
WORKDIR /build
COPY src/crocrap-web/package.json src/crocrap-web/package-lock.json ./
RUN npm ci --no-fund
COPY src/crocrap-web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble AS build
WORKDIR /build
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/CroCrap.Domain/*.csproj src/CroCrap.Domain/packages.lock.json src/CroCrap.Domain/
COPY src/CroCrap.Application/*.csproj src/CroCrap.Application/packages.lock.json src/CroCrap.Application/
COPY src/CroCrap.Infrastructure/*.csproj src/CroCrap.Infrastructure/packages.lock.json src/CroCrap.Infrastructure/
COPY src/CroCrap.Api/*.csproj src/CroCrap.Api/packages.lock.json src/CroCrap.Api/
RUN dotnet restore src/CroCrap.Api --locked-mode
COPY src/CroCrap.Domain/ src/CroCrap.Domain/
COPY src/CroCrap.Application/ src/CroCrap.Application/
COPY src/CroCrap.Infrastructure/ src/CroCrap.Infrastructure/
COPY src/CroCrap.Api/ src/CroCrap.Api/
RUN dotnet publish src/CroCrap.Api -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-noble
WORKDIR /app
RUN install -d -o app -g app /var/lib/crocrap/state
COPY --from=build /app/ ./
COPY --from=web /build/dist/crocrap-web/browser/ ./wwwroot/
COPY LICENSE /usr/share/licenses/crocrap/LICENSE
ENV ASPNETCORE_HTTP_PORTS=8080 CroCrap__StatePath=/var/lib/crocrap/state
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "CroCrap.Api.dll"]
