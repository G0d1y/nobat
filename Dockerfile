FROM node:24-alpine AS web
WORKDIR /app/web
COPY web/package*.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app
COPY src/Nobat/Nobat.csproj src/Nobat/
RUN dotnet restore src/Nobat
COPY src/ src/
COPY --from=web /app/src/Nobat/wwwroot src/Nobat/wwwroot
RUN dotnet publish src/Nobat -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
USER $APP_UID
ENTRYPOINT ["dotnet", "Nobat.dll"]
