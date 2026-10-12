FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props ./
COPY src/PlayVia/PlayVia.Domain/PlayVia.Domain.csproj src/PlayVia/PlayVia.Domain/
COPY src/PlayVia/PlayVia.Application/PlayVia.Application.csproj src/PlayVia/PlayVia.Application/
COPY src/PlayVia/PlayVia.Infrastructure/PlayVia.Infrastructure.csproj src/PlayVia/PlayVia.Infrastructure/
COPY src/PlayVia/PlayVia.Api/PlayVia.Api.csproj src/PlayVia/PlayVia.Api/
RUN dotnet restore src/PlayVia/PlayVia.Api/PlayVia.Api.csproj

COPY src/PlayVia/PlayVia.Domain/ src/PlayVia/PlayVia.Domain/
COPY src/PlayVia/PlayVia.Application/ src/PlayVia/PlayVia.Application/
COPY src/PlayVia/PlayVia.Infrastructure/ src/PlayVia/PlayVia.Infrastructure/
COPY src/PlayVia/PlayVia.Api/ src/PlayVia/PlayVia.Api/
RUN dotnet publish src/PlayVia/PlayVia.Api/PlayVia.Api.csproj --configuration Release --output /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
RUN mkdir -p /var/lib/playvia/data-protection \
    && chown -R $APP_UID:$APP_UID /var/lib/playvia/data-protection
COPY --from=build /app/publish ./
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "PlayVia.Api.dll"]
