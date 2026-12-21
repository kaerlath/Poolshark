FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Core/Poolshark.Core.csproj Core/
COPY Relay/Poolshark.Relay.csproj Relay/
RUN dotnet restore Relay/Poolshark.Relay.csproj
COPY Core/ Core/
COPY Relay/ Relay/
COPY repo.json ./
RUN dotnet publish Relay/Poolshark.Relay.csproj -c Release --no-restore -p:UseAppHost=false -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out/ ./
COPY LICENSE NOTICE ./
ENV ASPNETCORE_URLS=http://0.0.0.0:8080 DOTNET_EnableDiagnostics=0
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Poolshark.Relay.dll"]
