FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy Contracts first, then TicketWorker
COPY Contracts/ Contracts/
COPY TicketWorker/ TicketWorker/

RUN dotnet restore TicketWorker/TicketWorker.csproj
RUN dotnet publish TicketWorker/TicketWorker.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

RUN mkdir -p /app/data
ENTRYPOINT ["dotnet", "TicketWorker.dll"]