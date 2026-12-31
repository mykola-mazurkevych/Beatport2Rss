# Build stage
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build

WORKDIR /src

# Copy solution and configuration files
COPY ["Beatport2Rss.slnx", "."]
COPY ["Directory.Build.props", "."]
COPY ["Directory.Packages.props", "."]
COPY ["nuget.config", "."]

# Copy the Api project and its dependencies
COPY ["api/src/Beatport2Rss.Api/Beatport2Rss.Api.csproj", "api/src/Beatport2Rss.Api/"]
COPY ["api/src/Beatport2Rss.Api.Application/Beatport2Rss.Api.Application.csproj", "api/src/Beatport2Rss.Api.Application/"]
COPY ["api/src/Beatport2Rss.Api.Domain/Beatport2Rss.Api.Domain.csproj", "api/src/Beatport2Rss.Api.Domain/"]
COPY ["api/src/Beatport2Rss.Api.Infrastructure/Beatport2Rss.Api.Infrastructure.csproj", "api/src/Beatport2Rss.Api.Infrastructure/"]
COPY ["api/src/Beatport2Rss.Api.Jobs/Beatport2Rss.Api.Jobs.csproj", "api/src/Beatport2Rss.Api.Jobs/"]
COPY ["common/src/Beatport2Rss.Common.Beatport/Beatport2Rss.Common.Beatport.csproj", "common/src/Beatport2Rss.Common.Beatport/"]
COPY ["common/src/Beatport2Rss.Common.BeatportTokenProvider/Beatport2Rss.Common.BeatportTokenProvider.csproj", "common/src/Beatport2Rss.Common.BeatportTokenProvider/"]
COPY ["common/src/Beatport2Rss.Common.Domain/Beatport2Rss.Common.Domain.csproj", "common/src/Beatport2Rss.Common.Domain/"]
COPY ["common/src/Beatport2Rss.Common.Email/Beatport2Rss.Common.Email.csproj", "common/src/Beatport2Rss.Common.Email/"]
COPY ["common/src/Beatport2Rss.Common.Email.Resend/Beatport2Rss.Common.Email.Resend.csproj", "common/src/Beatport2Rss.Common.Email.Resend/"]
COPY ["common/src/Beatport2Rss.Common.EntityFrameworkCore/Beatport2Rss.Common.EntityFrameworkCore.csproj", "common/src/Beatport2Rss.Common.EntityFrameworkCore/"]
COPY ["common/src/Beatport2Rss.Common.FluentResults/Beatport2Rss.Common.FluentResults.csproj", "common/src/Beatport2Rss.Common.FluentResults/"]
COPY ["common/src/Beatport2Rss.Common.Grpc/Beatport2Rss.Common.Grpc.csproj", "common/src/Beatport2Rss.Common.Grpc/"]
COPY ["common/src/Beatport2Rss.Common.IntegrationEvents/Beatport2Rss.Common.IntegrationEvents.csproj", "common/src/Beatport2Rss.Common.IntegrationEvents/"]
COPY ["common/src/Beatport2Rss.Common.Miscellaneous/Beatport2Rss.Common.Miscellaneous.csproj", "common/src/Beatport2Rss.Common.Miscellaneous/"]
COPY ["common/src/Beatport2Rss.Common.Options/Beatport2Rss.Common.Options.csproj", "common/src/Beatport2Rss.Common.Options/"]
COPY ["common/src/Beatport2Rss.Common.Pagination/Beatport2Rss.Common.Pagination.csproj", "common/src/Beatport2Rss.Common.Pagination/"]
COPY ["common/src/Beatport2Rss.Common.Pagination.EntityFrameworkCore/Beatport2Rss.Common.Pagination.EntityFrameworkCore.csproj", "common/src/Beatport2Rss.Common.Pagination.EntityFrameworkCore/"]
COPY ["common/src/Beatport2Rss.Common.Scriban/Beatport2Rss.Common.Scriban.csproj", "common/src/Beatport2Rss.Common.Scriban/"]
COPY ["common/src/Beatport2Rss.Common.SharedKernel/Beatport2Rss.Common.SharedKernel.csproj", "common/src/Beatport2Rss.Common.SharedKernel/"]
COPY ["common/src/Beatport2Rss.Common.Validation/Beatport2Rss.Common.Validation.csproj", "common/src/Beatport2Rss.Common.Validation/"]
COPY ["common/src/Beatport2Rss.Common.Wolverine/Beatport2Rss.Common.Wolverine.csproj", "common/src/Beatport2Rss.Common.Wolverine/"]
COPY ["tools/src/Beatport2Rss.SourceGenerator/Beatport2Rss.SourceGenerator.csproj", "tools/src/Beatport2Rss.SourceGenerator/"]
COPY ["common/protos/", "common/protos/"]

# Restore dependencies
COPY ["common/src/Beatport2Rss.Common.Telemetry/Beatport2Rss.Common.Telemetry.csproj", "common/src/Beatport2Rss.Common.Telemetry/"]

RUN dotnet restore "api/src/Beatport2Rss.Api/Beatport2Rss.Api.csproj"

# Copy source code
COPY ["api/src/", "api/src/"]
COPY ["common/src/", "common/src/"]
COPY ["tools/src/Beatport2Rss.SourceGenerator/", "tools/src/Beatport2Rss.SourceGenerator/"]

# Build the project
RUN dotnet build "api/src/Beatport2Rss.Api/Beatport2Rss.Api.csproj" -c Release -o /app/build

# Publish stage
FROM build AS publish
RUN dotnet publish "api/src/Beatport2Rss.Api/Beatport2Rss.Api.csproj" -c Release -o /app/publish

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime

WORKDIR /app

RUN apt-get update && apt-get install -y --no-install-recommends \
    curl \
    ca-certificates \
    && rm -rf /var/lib/apt/lists/*

COPY --from=publish /app/publish .

EXPOSE 8080

ENV ASPNETCORE_HTTP_PORTS=8080

USER $APP_UID

ENTRYPOINT ["dotnet", "Beatport2Rss.Api.dll"]
