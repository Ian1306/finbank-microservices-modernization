FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY audit-service/AuditService.csproj audit-service/
RUN dotnet restore audit-service/AuditService.csproj

COPY audit-service/ audit-service/
WORKDIR /src/audit-service

RUN dotnet publish AuditService.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app

COPY --from=build /app/publish .

EXPOSE 8080

ENTRYPOINT ["dotnet", "AuditService.dll"]