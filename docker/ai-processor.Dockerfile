# AI Processor for Fargate (prod, Graviton). Build from the repository root:
#   docker buildx build --platform linux/arm64 -f docker/ai-processor.Dockerfile -t <image> .
# The SDK stage runs on the build machine and cross-compiles, so an x64 runner needs no emulation.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG TARGETARCH
WORKDIR /src
COPY JobAggregator.DataAccess/*.csproj JobAggregator.DataAccess/
COPY JobAggregator.BusinessLogic/*.csproj JobAggregator.BusinessLogic/
COPY JobAggregator.Presentation/*.csproj JobAggregator.Presentation/
RUN dotnet restore JobAggregator.Presentation/JobAggregator.Presentation.csproj -a $TARGETARCH
COPY JobAggregator.DataAccess/ JobAggregator.DataAccess/
COPY JobAggregator.BusinessLogic/ JobAggregator.BusinessLogic/
COPY JobAggregator.Presentation/ JobAggregator.Presentation/
RUN dotnet publish JobAggregator.Presentation/JobAggregator.Presentation.csproj -c Release -a $TARGETARCH \
    --no-restore --self-contained false -p:UseAppHost=false -o /app

# Chiseled Ubuntu: no shell or package manager, runs as a non-root user. "extra" keeps ICU and time zones, like the
# Lambda runtime, so Vietnamese text is compared and formatted the same way in dev (Lambda) and prod (Fargate).
FROM mcr.microsoft.com/dotnet/aspnet:8.0-noble-chiseled-extra
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "JobAggregator.Presentation.dll", "process-scrape"]
