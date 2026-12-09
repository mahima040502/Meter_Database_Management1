
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

# Copy complete Backend folder, including build configuration files
COPY Backend/ Backend/

# Restore after copying all source and configuration files
RUN dotnet restore Backend/MDMS.API/MDMS.API.csproj --force --no-cache

# Publish the API
RUN dotnet publish Backend/MDMS.API/MDMS.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

WORKDIR /app

EXPOSE 8080

ENV ASPNETCORE_URLS=http://+:8080

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "MDMS.API.dll"]
