FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/ModularBank/ModularBank.csproj src/ModularBank/
RUN dotnet restore src/ModularBank/ModularBank.csproj
COPY src/ModularBank/ src/ModularBank/
RUN dotnet publish src/ModularBank/ModularBank.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "ModularBank.dll"]
