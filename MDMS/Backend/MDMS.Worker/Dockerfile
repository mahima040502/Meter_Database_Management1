FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Backend/MDMS.Domain/MDMS.Domain.csproj Backend/MDMS.Domain/
COPY Backend/MDMS.Application/MDMS.Application.csproj Backend/MDMS.Application/
COPY Backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj Backend/MDMS.Infrastructure/
COPY Backend/MDMS.Worker/MDMS.Worker.csproj Backend/MDMS.Worker/
RUN dotnet restore Backend/MDMS.Worker/MDMS.Worker.csproj
COPY Backend/ Backend/
RUN dotnet publish Backend/MDMS.Worker/MDMS.Worker.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "MDMS.Worker.dll"]
