FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/YemekDestek.Web/YemekDestek.Web.csproj src/YemekDestek.Web/
RUN dotnet restore src/YemekDestek.Web/YemekDestek.Web.csproj
COPY src/ src/
RUN dotnet publish src/YemekDestek.Web/YemekDestek.Web.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .

# TLS terminates at the reverse proxy in front of the container.
ENV ASPNETCORE_HTTP_PORTS=8080 \
    HttpsRedirection__Enabled=false \
    ReverseProxy__Enabled=true \
    DataProtection__KeysPath=/keys \
    TZ=Europe/Istanbul

RUN mkdir -p /keys && chown $APP_UID /keys
VOLUME /keys
USER $APP_UID
EXPOSE 8080
# Liveness: GET /health (the runtime image has no curl, so the proxy or orchestrator probes it).
ENTRYPOINT ["dotnet", "YemekDestek.Web.dll"]
