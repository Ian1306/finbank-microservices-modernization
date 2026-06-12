FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY audit-service/AuditService.csproj audit-service/
COPY building-blocks/Contracts/FinBank.Contracts.csproj building-blocks/Contracts/
RUN dotnet restore audit-service/AuditService.csproj

COPY audit-service/ audit-service/
COPY building-blocks/Contracts/ building-blocks/Contracts/
WORKDIR /src/audit-service

RUN dotnet publish AuditService.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app

COPY --from=build /app/publish .

EXPOSE 8080

ENTRYPOINT ["dotnet", "AuditService.dll"]
