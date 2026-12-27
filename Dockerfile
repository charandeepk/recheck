FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY api/*.csproj .
RUN dotnet restore
COPY api .
RUN dotnet publish -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV PLAYWRIGHT_BROWSERS_PATH=/browsers
RUN dotnet Recheck.Api.dll install-browser
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "Recheck.Api.dll"]
