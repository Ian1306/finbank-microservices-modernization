FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY notifications-service/NotificationsService.csproj notifications-service/
RUN dotnet restore notifications-service/NotificationsService.csproj
COPY notifications-service/ notifications-service/
RUN dotnet publish notifications-service/NotificationsService.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "NotificationsService.dll"]
