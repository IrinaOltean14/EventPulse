FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy Contracts first, then AnalyticsWorker
COPY Contracts/ Contracts/
COPY AnalyticsWorker/ AnalyticsWorker/

RUN dotnet restore AnalyticsWorker/AnalyticsWorker.csproj
RUN dotnet publish AnalyticsWorker/AnalyticsWorker.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

RUN mkdir -p /app/data
ENTRYPOINT ["dotnet", "AnalyticsWorker.dll"]