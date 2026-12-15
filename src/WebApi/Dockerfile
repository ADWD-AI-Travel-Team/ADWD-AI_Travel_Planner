# Build and run the ASP.NET Core Web API for a container platform (Render, Fly.io, ...).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first so cached layers survive source-only changes.
COPY global.json ./
COPY src/WebApi/AITravelPlanner.WebApi.csproj src/WebApi/
COPY src/Application/AITravelPlanner.Application.csproj src/Application/
COPY src/Infrastructure/AITravelPlanner.Infrastructure.csproj src/Infrastructure/
COPY src/Domain/AITravelPlanner.Domain.csproj src/Domain/
RUN dotnet restore src/WebApi/AITravelPlanner.WebApi.csproj

COPY src/ src/
COPY atp-data-export/ atp-data-export/
RUN dotnet publish src/WebApi/AITravelPlanner.WebApi.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app ./
ENV ASPNETCORE_URLS=http://0.0.0.0:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "AITravelPlanner.WebApi.dll"]
