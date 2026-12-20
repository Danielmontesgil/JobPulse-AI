# Stage 1: Build & publish using the full .NET 9 SDK
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Copy csproj first to leverage Docker layer caching for NuGet restore
COPY src/JobPulse.Api/JobPulse.Api.csproj src/JobPulse.Api/
RUN dotnet restore src/JobPulse.Api/JobPulse.Api.csproj

# Copy source code and publish Release build
COPY src/JobPulse.Api/ src/JobPulse.Api/
RUN dotnet publish src/JobPulse.Api/JobPulse.Api.csproj -c Release -o /app/publish --no-restore

# Stage 2: Lightweight runtime-only image (no SDK, no source code)
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app

# Run as non-root user provided by official .NET 9 images
USER app

COPY --from=build /app/publish .

ARG GIT_SHA=local
ARG BUILD_TIME=local

ENV ASPNETCORE_URLS=http://+:8080 \
    App__GitSha=$GIT_SHA \
    App__BuildTime=$BUILD_TIME
EXPOSE 8080

ENTRYPOINT ["dotnet", "JobPulse.Api.dll"]