FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY SalesBasic.sln ./
COPY src/SalesBasic.Api/SalesBasic.Api.csproj src/SalesBasic.Api/
COPY src/SalesBasic.Agents/SalesBasic.Agents.csproj src/SalesBasic.Agents/
COPY src/SalesBasic.Core/SalesBasic.Core.csproj src/SalesBasic.Core/
COPY src/SalesBasic.Infrastructure/SalesBasic.Infrastructure.csproj src/SalesBasic.Infrastructure/
COPY tests/SalesBasic.Tests/SalesBasic.Tests.csproj tests/SalesBasic.Tests/
RUN dotnet restore SalesBasic.sln
COPY . .
RUN dotnet publish src/SalesBasic.Api/SalesBasic.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
ENV SalesBasic__DataPath=/app/data
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "SalesBasic.Api.dll"]
