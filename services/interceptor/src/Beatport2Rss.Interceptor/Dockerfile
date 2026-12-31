# Build stage
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build

WORKDIR /src

# Copy solution and configuration files
COPY ["Beatport2Rss.slnx", "."]
COPY ["Directory.Build.props", "."]
COPY ["Directory.Packages.props", "."]
COPY ["nuget.config", "."]

# Copy the Interceptor project and its dependencies
COPY ["services/interceptor/src/Beatport2Rss.Interceptor/Beatport2Rss.Interceptor.csproj", "services/interceptor/src/Beatport2Rss.Interceptor/"]
COPY ["common/protos/", "common/protos/"]

# Restore dependencies
COPY ["common/src/Beatport2Rss.Common.Telemetry/Beatport2Rss.Common.Telemetry.csproj", "common/src/Beatport2Rss.Common.Telemetry/"]

RUN dotnet restore "services/interceptor/src/Beatport2Rss.Interceptor/Beatport2Rss.Interceptor.csproj"

COPY ["common/src/Beatport2Rss.Common.Telemetry/", "common/src/Beatport2Rss.Common.Telemetry/"]

# Copy source code
COPY ["services/interceptor/src/", "services/interceptor/src/"]

# Build the project
RUN dotnet build "services/interceptor/src/Beatport2Rss.Interceptor/Beatport2Rss.Interceptor.csproj" -c Release -o /app/build

# Publish stage
FROM build AS publish
RUN dotnet publish "services/interceptor/src/Beatport2Rss.Interceptor/Beatport2Rss.Interceptor.csproj" -c Release -o /app/publish

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime

WORKDIR /app

ENV DEBIAN_FRONTEND=noninteractive

# Update package lists and install PuppeteerSharp/Chromium dependencies in one layer
RUN apt-get update && apt-get install -y --no-install-recommends \
    libx11-6 \
    libxext6 \
    libxrender1 \
    libxrandr2 \
    libpango-1.0-0 \
    libatk1.0-0 \
    libatk-bridge2.0-0 \
    libcups2 \
    libdbus-1-3 \
    libexpat1 \
    libfontconfig1 \
    libgbm1 \
    libglib2.0-0 \
    libgtk-3-0 \
    libnspr4 \
    libnss3 \
    libpulse0 \
    libasound2t64 \
    libxcomposite1 \
    libxcursor1 \
    libxi6 \
    libxtst6 \
    libxss1 \
    libx11-xcb1 \
    libxdamage1 \
    libxkbcommon0 \
    libxcb1 \
    libxfixes3 \
    libgcc-s1 \
    libatspi2.0-0 \
    libappindicator3-1 \
    fonts-liberation \
    ca-certificates \
    curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=publish /app/publish .

# Expose gRPC port
EXPOSE 5000

# Set environment variables
ENV ASPNETCORE_HTTP_PORT=5000

USER $APP_UID

ENTRYPOINT ["dotnet", "Beatport2Rss.Interceptor.dll"]
