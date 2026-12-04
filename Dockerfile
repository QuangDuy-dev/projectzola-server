# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.targets ./
COPY src/MySocialApp.Domain/MySocialApp.Domain.csproj src/MySocialApp.Domain/
COPY src/MySocialApp.Application/MySocialApp.Application.csproj src/MySocialApp.Application/
COPY src/MySocialApp.Infrastructure/MySocialApp.Infrastructure.csproj src/MySocialApp.Infrastructure/
COPY src/MySocialApp.Api/MySocialApp.Api.csproj src/MySocialApp.Api/

RUN dotnet restore src/MySocialApp.Api/MySocialApp.Api.csproj

COPY src/ src/
RUN dotnet publish src/MySocialApp.Api/MySocialApp.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Install FFmpeg for video/audio processing and curl for healthchecks
RUN apt-get update \
    && apt-get install -y --no-install-recommends ffmpeg ca-certificates \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

# Bind dynamically to Railway's PORT environment variable (fallback to 8080)
ENTRYPOINT ["sh", "-c", "exec dotnet MySocialApp.Api.dll --urls=http://0.0.0.0:${PORT:-8080}"]
