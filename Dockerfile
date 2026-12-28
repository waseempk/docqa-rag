# 1. Build the React app
FROM node:24-alpine AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

# 2. Build both .NET programs. Release leaves out the attack files used by the evals.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/ ./src/
RUN dotnet publish src/DocQa.Api -c Release -o /app && dotnet publish src/DocQa.Worker -c Release -o /worker

# 3. The worker: embeds files, and updates the database when run with "migrate"
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS worker
WORKDIR /app
COPY --from=build /worker ./
RUN mkdir /secrets && chown $APP_UID /secrets
USER $APP_UID
ENTRYPOINT ["dotnet", "DocQa.Worker.dll"]

# 4. The web app
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS app
WORKDIR /app
COPY --from=build /app ./
COPY --from=web /web/dist ./wwwroot
# Keys that protect the sign-in cookie, kept in a volume so restarts don't sign everyone out
RUN mkdir /keys /secrets && chown $APP_UID /keys /secrets
USER $APP_UID
ENTRYPOINT ["dotnet", "DocQa.Api.dll"]
