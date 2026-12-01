FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/SaludConecta.Gateway/SaludConecta.Gateway.csproj src/SaludConecta.Gateway/
RUN dotnet restore src/SaludConecta.Gateway/SaludConecta.Gateway.csproj

COPY src/SaludConecta.Gateway/ src/SaludConecta.Gateway/
RUN dotnet publish src/SaludConecta.Gateway/SaludConecta.Gateway.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "SaludConecta.Gateway.dll"]
