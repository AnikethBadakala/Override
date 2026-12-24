# Stage 1: Build (.NET 10 SDK)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Override.sln ./
COPY Override.Api/Override.Api.csproj Override.Api/
RUN dotnet restore Override.Api/Override.Api.csproj

COPY Override.Api/ Override.Api/
RUN dotnet publish Override.Api/Override.Api.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# Stage 2: Runtime (.NET 10 ASP.NET Core)
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Install CA certificates for outbound TLS / PostgreSQL SSL Mode=VerifyFull
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_ENVIRONMENT=Production
ENV DOTNET_EnableDiagnostics=0
ENV PORT=10000

EXPOSE 10000

# Run as the built-in non-root app user for container hardening
COPY --from=build --chown=app:app /app/publish .
USER app

# Honor Render's PORT environment variable cleanly
ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=\"http://+:${PORT:-10000}\" exec dotnet Override.Api.dll"]
