FROM node:22-bookworm-slim AS frontend
WORKDIR /src
COPY src/resolvanta-ui/package.json src/resolvanta-ui/package-lock.json ./
RUN npm ci
COPY src/resolvanta-ui/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS publish
WORKDIR /src
COPY src/Resolvanta.Web/Resolvanta.Web.csproj Resolvanta.Web/
RUN dotnet restore Resolvanta.Web/Resolvanta.Web.csproj
COPY src/Resolvanta.Web/ Resolvanta.Web/
COPY --from=frontend /src/dist/resolvanta-ui/browser/ Resolvanta.Web/wwwroot/
RUN dotnet publish Resolvanta.Web/Resolvanta.Web.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=publish /app/ ./
COPY --chmod=755 src/Resolvanta.Web/container-entrypoint.sh /usr/local/bin/resolvanta
ENV HOME=/home/app
ENV ASPNETCORE_HTTP_PORTS=8080
ENV IncidentAttachments__Directory=/var/lib/resolvanta/attachments
RUN mkdir -p /var/lib/resolvanta/attachments && chown "$APP_UID" /var/lib/resolvanta/attachments
EXPOSE 8080
ENTRYPOINT ["/usr/local/bin/resolvanta"]
