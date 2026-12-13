FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY src/PropertyExpert.Api/PropertyExpert.Api.csproj src/PropertyExpert.Api/
RUN dotnet restore src/PropertyExpert.Api
COPY src/PropertyExpert.Api src/PropertyExpert.Api/
RUN dotnet publish src/PropertyExpert.Api -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "PropertyExpert.Api.dll"]