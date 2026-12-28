# 1. Build the React app
FROM node:24-alpine AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

# 2. Build the .NET app
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/ ./src/
RUN dotnet publish src/DocQa.Api -c Release -o /app

# 3. Only what is needed to run
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app ./
COPY src/DocQa.Api/Data ./Data
COPY --from=web /web/dist ./wwwroot
# Keys that protect the sign-in cookie, kept in a volume so restarts don't sign everyone out
RUN mkdir /keys && chown $APP_UID /keys
USER $APP_UID
ENTRYPOINT ["dotnet", "DocQa.Api.dll"]
