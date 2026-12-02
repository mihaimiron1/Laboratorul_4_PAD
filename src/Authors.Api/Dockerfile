# Build from the repository root:  docker build -f src/Authors.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Lab4.Common/Lab4.Common.csproj src/Lab4.Common/
COPY src/Authors.Api/Authors.Api.csproj src/Authors.Api/
RUN dotnet restore src/Authors.Api/Authors.Api.csproj
COPY src/Lab4.Common/ src/Lab4.Common/
COPY src/Authors.Api/ src/Authors.Api/
RUN dotnet publish src/Authors.Api/Authors.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "Authors.Api.dll"]
