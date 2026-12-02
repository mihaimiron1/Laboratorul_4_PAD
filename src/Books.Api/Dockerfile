# Build from the repository root:  docker build -f src/Books.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Lab4.Common/Lab4.Common.csproj src/Lab4.Common/
COPY src/Books.Api/Books.Api.csproj src/Books.Api/
RUN dotnet restore src/Books.Api/Books.Api.csproj
COPY src/Lab4.Common/ src/Lab4.Common/
COPY src/Books.Api/ src/Books.Api/
RUN dotnet publish src/Books.Api/Books.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "Books.Api.dll"]
