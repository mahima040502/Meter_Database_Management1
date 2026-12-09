FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Frontend/MDMS.Web/MDMS.Web.csproj Frontend/MDMS.Web/
RUN dotnet restore Frontend/MDMS.Web/MDMS.Web.csproj
COPY Frontend/ Frontend/
RUN dotnet publish Frontend/MDMS.Web/MDMS.Web.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "MDMS.Web.dll"]
