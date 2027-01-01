# POC-10: Private Notes sync service container.
# Build context is the repository root so the POC-09 service's relative
# project reference (../../POC-06) and embedded db/server.sql resolve.
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e AS build
WORKDIR /src

COPY spikes/POC-06/src/PrivateNotes.Poc06.Crypto/PrivateNotes.Poc06.Crypto.csproj spikes/POC-06/src/PrivateNotes.Poc06.Crypto/
COPY spikes/POC-06/src/PrivateNotes.Poc06.Crypto/packages.lock.json spikes/POC-06/src/PrivateNotes.Poc06.Crypto/
COPY spikes/POC-09/src/PrivateNotes.Poc09.Service/PrivateNotes.Poc09.Service.csproj spikes/POC-09/src/PrivateNotes.Poc09.Service/
COPY spikes/POC-09/src/PrivateNotes.Poc09.Service/packages.lock.json spikes/POC-09/src/PrivateNotes.Poc09.Service/
COPY db/server.sql db/server.sql
RUN dotnet restore spikes/POC-09/src/PrivateNotes.Poc09.Service/PrivateNotes.Poc09.Service.csproj --locked-mode

COPY spikes/POC-06/src/PrivateNotes.Poc06.Crypto/ spikes/POC-06/src/PrivateNotes.Poc06.Crypto/
COPY spikes/POC-09/src/PrivateNotes.Poc09.Service/ spikes/POC-09/src/PrivateNotes.Poc09.Service/

RUN dotnet publish spikes/POC-09/src/PrivateNotes.Poc09.Service/PrivateNotes.Poc09.Service.csproj \
    -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb AS runtime
WORKDIR /app
COPY --from=build /app/publish .

# Non-root runtime user; the only writable path is the /data volume.
RUN groupadd --system --gid 10001 pn \
    && useradd --system --uid 10001 --gid pn --home-dir /app pn \
    && mkdir -p /data && chown pn:pn /data

ENV Pn__DataDir=/data \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 \
    ASPNETCORE_URLS=https://+:8443 \
    ASPNETCORE_Kestrel__Certificates__Default__Path=/run/secrets/tls.pfx
USER pn
EXPOSE 8443
VOLUME ["/data"]
ENTRYPOINT ["dotnet", "PrivateNotes.Poc09.Service.dll"]
