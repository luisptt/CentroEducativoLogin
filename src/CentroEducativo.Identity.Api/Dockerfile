FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build

WORKDIR /src

COPY ["src/CentroEducativo.Identity.Api/CentroEducativo.Identity.Api.csproj", \
      "src/CentroEducativo.Identity.Api/"]

RUN dotnet restore \
    "src/CentroEducativo.Identity.Api/CentroEducativo.Identity.Api.csproj"

COPY . .

WORKDIR "/src/src/CentroEducativo.Identity.Api"

RUN dotnet publish \
    "CentroEducativo.Identity.Api.csproj" \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false


FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final

WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080

EXPOSE 8080

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "CentroEducativo.Identity.Api.dll"]