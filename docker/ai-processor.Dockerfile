# AI Processor for Fargate (prod, Graviton). Build from the repository root:
#   docker buildx build --platform linux/arm64 -f docker/ai-processor.Dockerfile -t <image> .
# The SDK stage runs on the build machine and cross-compiles, so an x64 runner needs no emulation.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /src
# Project files first, so the restore layer is reused while only code changes.
COPY src/JobAggregator.Domain/*.csproj src/JobAggregator.Domain/
COPY src/JobAggregator.Application/*.csproj src/JobAggregator.Application/
COPY src/JobAggregator.Infrastructure/*.csproj src/JobAggregator.Infrastructure/
COPY src/JobAggregator.Presentation/*.csproj src/JobAggregator.Presentation/
RUN dotnet restore src/JobAggregator.Presentation/JobAggregator.Presentation.csproj -a $TARGETARCH
COPY src/ src/
RUN dotnet publish src/JobAggregator.Presentation/JobAggregator.Presentation.csproj -c Release -a $TARGETARCH \
    --no-restore --self-contained false -p:UseAppHost=false -o /app

# Chiseled Ubuntu: no shell or package manager, runs as a non-root user. "extra" keeps ICU and time zones, like the
# Lambda runtime, so Vietnamese text is compared and formatted the same way in dev (Lambda) and prod (Fargate).
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "JobAggregator.Presentation.dll", "process-scrape"]
