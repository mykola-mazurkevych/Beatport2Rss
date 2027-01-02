FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build

WORKDIR /src

COPY ["Beatport2Rss.slnx", "."]
COPY ["Directory.Build.props", "."]
COPY ["Directory.Packages.props", "."]
COPY ["nuget.config", "."]

COPY ["services/builder/src/Beatport2Rss.Builder.Application/Beatport2Rss.Builder.Application.csproj", "services/builder/src/Beatport2Rss.Builder.Application/"]
COPY ["services/builder/src/Beatport2Rss.Builder.Domain/Beatport2Rss.Builder.Domain.csproj", "services/builder/src/Beatport2Rss.Builder.Domain/"]
COPY ["services/builder/src/Beatport2Rss.Builder.Infrastructure/Beatport2Rss.Builder.Infrastructure.csproj", "services/builder/src/Beatport2Rss.Builder.Infrastructure/"]
COPY ["services/builder/src/Beatport2Rss.Builder.Jobs/Beatport2Rss.Builder.Jobs.csproj", "services/builder/src/Beatport2Rss.Builder.Jobs/"]
COPY ["common/src/Beatport2Rss.Common.Beatport/Beatport2Rss.Common.Beatport.csproj", "common/src/Beatport2Rss.Common.Beatport/"]
COPY ["common/src/Beatport2Rss.Common.Domain/Beatport2Rss.Common.Domain.csproj", "common/src/Beatport2Rss.Common.Domain/"]
COPY ["common/src/Beatport2Rss.Common.EntityFrameworkCore/Beatport2Rss.Common.EntityFrameworkCore.csproj", "common/src/Beatport2Rss.Common.EntityFrameworkCore/"]
COPY ["common/src/Beatport2Rss.Common.FluentResults/Beatport2Rss.Common.FluentResults.csproj", "common/src/Beatport2Rss.Common.FluentResults/"]
COPY ["common/src/Beatport2Rss.Common.IntegrationEvents/Beatport2Rss.Common.IntegrationEvents.csproj", "common/src/Beatport2Rss.Common.IntegrationEvents/"]
COPY ["services/builder/src/Beatport2Rss.Builder/Beatport2Rss.Builder.csproj", "services/builder/src/Beatport2Rss.Builder/"]
COPY ["common/src/Beatport2Rss.Common.Miscellaneous/Beatport2Rss.Common.Miscellaneous.csproj", "common/src/Beatport2Rss.Common.Miscellaneous/"]
COPY ["common/src/Beatport2Rss.Common.Options/Beatport2Rss.Common.Options.csproj", "common/src/Beatport2Rss.Common.Options/"]
COPY ["common/src/Beatport2Rss.Common.Scriban/Beatport2Rss.Common.Scriban.csproj", "common/src/Beatport2Rss.Common.Scriban/"]
COPY ["common/src/Beatport2Rss.Common.Wolverine/Beatport2Rss.Common.Wolverine.csproj", "common/src/Beatport2Rss.Common.Wolverine/"]
COPY ["common/src/Beatport2Rss.Common.SharedKernel/Beatport2Rss.Common.SharedKernel.csproj", "common/src/Beatport2Rss.Common.SharedKernel/"]
COPY ["common/src/Beatport2Rss.Common.Validation/Beatport2Rss.Common.Validation.csproj", "common/src/Beatport2Rss.Common.Validation/"]
COPY ["tools/src/Beatport2Rss.SourceGenerator/Beatport2Rss.SourceGenerator.csproj", "tools/src/Beatport2Rss.SourceGenerator/"]

COPY ["common/src/Beatport2Rss.Common.Telemetry/Beatport2Rss.Common.Telemetry.csproj", "common/src/Beatport2Rss.Common.Telemetry/"]

RUN dotnet restore "services/builder/src/Beatport2Rss.Builder/Beatport2Rss.Builder.csproj"

COPY ["common/src/Beatport2Rss.Common.Telemetry/", "common/src/Beatport2Rss.Common.Telemetry/"]

COPY ["services/builder/src/", "services/builder/src/"]
COPY ["common/src/Beatport2Rss.Common.Beatport/", "common/src/Beatport2Rss.Common.Beatport/"]
COPY ["common/src/Beatport2Rss.Common.Domain/", "common/src/Beatport2Rss.Common.Domain/"]
COPY ["common/src/Beatport2Rss.Common.EntityFrameworkCore/", "common/src/Beatport2Rss.Common.EntityFrameworkCore/"]
COPY ["common/src/Beatport2Rss.Common.FluentResults/", "common/src/Beatport2Rss.Common.FluentResults/"]
COPY ["common/src/Beatport2Rss.Common.IntegrationEvents/", "common/src/Beatport2Rss.Common.IntegrationEvents/"]
COPY ["common/src/Beatport2Rss.Common.Miscellaneous/", "common/src/Beatport2Rss.Common.Miscellaneous/"]
COPY ["common/src/Beatport2Rss.Common.Options/", "common/src/Beatport2Rss.Common.Options/"]
COPY ["common/src/Beatport2Rss.Common.Scriban/", "common/src/Beatport2Rss.Common.Scriban/"]
COPY ["common/src/Beatport2Rss.Common.SharedKernel/", "common/src/Beatport2Rss.Common.SharedKernel/"]
COPY ["common/src/Beatport2Rss.Common.Validation/", "common/src/Beatport2Rss.Common.Validation/"]
COPY ["common/src/Beatport2Rss.Common.Wolverine/", "common/src/Beatport2Rss.Common.Wolverine/"]
COPY ["tools/src/Beatport2Rss.SourceGenerator/", "tools/src/Beatport2Rss.SourceGenerator/"]
COPY ["common/protos/", "common/protos/"]

RUN dotnet publish "services/builder/src/Beatport2Rss.Builder/Beatport2Rss.Builder.csproj" -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime

WORKDIR /app

RUN apt-get update && apt-get install -y --no-install-recommends \
    curl \
    ca-certificates \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

# gRPC and health ports
EXPOSE 5000 5001

USER $APP_UID

ENTRYPOINT ["dotnet", "Beatport2Rss.Builder.dll"]
