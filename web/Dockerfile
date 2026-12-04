# The coach and manager web panel: static files only, served by an unprivileged nginx with a strict policy. It holds no
# secret and talks to the API by its public address, so it can live in its own container, cut off from the server and
# the database. Built from the repository root:
#   docker build -f web/Dockerfile -t splitbox-web .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY global.json Directory.Build.props .editorconfig ./
COPY src/ErgApp.Contracts/ src/ErgApp.Contracts/
COPY src/ErgApp.Domain/ src/ErgApp.Domain/
COPY web/ErgApp.Web/ web/ErgApp.Web/
RUN dotnet publish web/ErgApp.Web/ErgApp.Web.csproj --configuration Release --output /out \
    && rm -f /out/wwwroot/config.json /out/wwwroot/config.json.gz /out/wwwroot/config.json.br \
    && find /out/wwwroot -name '*.br' -delete

FROM nginxinc/nginx-unprivileged:1.29-alpine AS runtime
COPY --from=build /out/wwwroot /usr/share/nginx/html
COPY web/deploy/default.conf.template /etc/nginx/templates/default.conf.template
COPY web/deploy/10-splitbox-check.sh /docker-entrypoint.d/10-splitbox-check.sh
# Only the variables this image uses go into its configuration; nginx's own ($uri, $host…) stay as they are.
ENV NGINX_ENVSUBST_FILTER=^SPLITBOX_ \
    SPLITBOX_API_URL=
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=3s CMD wget -q -O /dev/null http://127.0.0.1:8080/healthz || exit 1
