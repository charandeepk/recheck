FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY api/*.csproj .
RUN dotnet restore -r linux-x64
COPY api .
RUN dotnet publish -c Release -r linux-x64 --self-contained false -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build --chown=app /app .
ENV PLAYWRIGHT_BROWSERS_PATH=/browsers
# These keep it inside 512 MB, the size of a small free host.
ENV NODE_OPTIONS=--max-old-space-size=100 DOTNET_gcConcurrent=0 DOTNET_GCConserveMemory=7 DOTNET_TieredPGO=0 ASPNETCORE_FORWARDEDHEADERS_ENABLED=true
RUN apt-get update && apt-get install -y --no-install-recommends libatomic1 && dotnet Recheck.Api.dll install-browser && rm -rf /var/lib/apt/lists/*
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "Recheck.Api.dll"]
