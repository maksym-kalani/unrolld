FROM node:24-bookworm-slim AS web
WORKDIR /web
COPY src/Unrolld.Web/package*.json ./
RUN npm ci --no-fund
COPY src/Unrolld.Web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Unrolld.sln Directory.Build.props ./
COPY src/Unrolld.Api/Unrolld.Api.csproj src/Unrolld.Api/
COPY src/Unrolld.Business/Unrolld.Business.csproj src/Unrolld.Business/
COPY src/Unrolld.Data/Unrolld.Data.csproj src/Unrolld.Data/
COPY src/Unrolld.Jobs/Unrolld.Jobs.csproj src/Unrolld.Jobs/
COPY tests/Unrolld.Business.Tests/Unrolld.Business.Tests.csproj tests/Unrolld.Business.Tests/
RUN dotnet restore src/Unrolld.Api/Unrolld.Api.csproj

COPY .editorconfig ./
COPY src/ src/
COPY --from=web /web/dist src/Unrolld.Web/dist/
RUN dotnet publish src/Unrolld.Api/Unrolld.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:BuildFrontend=false \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish ./

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "Unrolld.Api.dll"]