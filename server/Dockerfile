# Built from the repository root so the server can use the shared projects:
#   docker build -f server/Dockerfile -t ergapp-server .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY global.json Directory.Build.props .editorconfig ./
COPY src/ErgApp.Contracts/ src/ErgApp.Contracts/
COPY server/ server/
# The commit the image is built from (CI passes it), so the server can say which build it is.
ARG SOURCE_REVISION=
RUN dotnet publish server/src/ErgApp.Server.Api/ErgApp.Server.Api.csproj --configuration Release --output /app -p:SourceRevisionId=${SOURCE_REVISION}

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
# The PostgreSQL driver looks for Kerberos at start; without it, it logs an error on every start.
RUN apt-get update \
    && apt-get install --yes --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "ErgApp.Server.Api.dll"]
