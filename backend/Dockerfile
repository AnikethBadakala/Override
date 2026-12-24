# Stage 1: Build
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Override.sln ./
COPY Override.Api/Override.Api.csproj Override.Api/
RUN dotnet restore Override.Api/Override.Api.csproj

COPY Override.Api/ Override.Api/
RUN dotnet publish Override.Api/Override.Api.csproj -c Release -o /app/publish --no-restore

# Stage 2: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Override.Api.dll"]
