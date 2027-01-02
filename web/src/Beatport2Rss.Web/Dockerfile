FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build

WORKDIR /src

COPY ["Directory.Build.props", "."]
COPY ["Directory.Packages.props", "."]
COPY ["nuget.config", "."]
COPY ["web/src/Beatport2Rss.Web/Beatport2Rss.Web.csproj", "web/src/Beatport2Rss.Web/"]

COPY ["common/src/Beatport2Rss.Common.Miscellaneous/", "common/src/Beatport2Rss.Common.Miscellaneous/"]
COPY ["common/src/Beatport2Rss.Common.Options/", "common/src/Beatport2Rss.Common.Options/"]
COPY ["common/src/Beatport2Rss.Common.Cache.Redis/", "common/src/Beatport2Rss.Common.Cache.Redis/"]

COPY ["web/src/Beatport2Rss.Web.Application/Beatport2Rss.Web.Application.csproj", "web/src/Beatport2Rss.Web.Application/"]
COPY ["web/src/Beatport2Rss.Web.Infrastructure/Beatport2Rss.Web.Infrastructure.csproj", "web/src/Beatport2Rss.Web.Infrastructure/"]

COPY ["common/src/Beatport2Rss.Common.Telemetry/", "common/src/Beatport2Rss.Common.Telemetry/"]

RUN dotnet restore "web/src/Beatport2Rss.Web/Beatport2Rss.Web.csproj"

COPY ["web/src/Beatport2Rss.Web/", "web/src/Beatport2Rss.Web/"]

COPY ["web/src/Beatport2Rss.Web.Application/", "web/src/Beatport2Rss.Web.Application/"]
COPY ["web/src/Beatport2Rss.Web.Infrastructure/", "web/src/Beatport2Rss.Web.Infrastructure/"]

RUN dotnet publish "web/src/Beatport2Rss.Web/Beatport2Rss.Web.csproj" \
    --configuration Release \
    --no-restore \
    --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime

WORKDIR /app

RUN apt-get update && apt-get install -y --no-install-recommends \
    curl \
    ca-certificates \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

EXPOSE 8080

ENV ASPNETCORE_HTTP_PORTS=8080

RUN mkdir /keys && chown $APP_UID /keys

USER $APP_UID

ENTRYPOINT ["dotnet", "Beatport2Rss.Web.dll"]
