FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build

WORKDIR /src

COPY ["src/CentroEducativo.Audit.Worker/CentroEducativo.Audit.Worker.csproj", \
      "src/CentroEducativo.Audit.Worker/"]

RUN dotnet restore \
    "src/CentroEducativo.Audit.Worker/CentroEducativo.Audit.Worker.csproj"

COPY . .

WORKDIR "/src/src/CentroEducativo.Audit.Worker"

RUN dotnet publish \
    "CentroEducativo.Audit.Worker.csproj" \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false


FROM mcr.microsoft.com/dotnet/runtime:8.0 AS final

WORKDIR /app

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "CentroEducativo.Audit.Worker.dll"]
