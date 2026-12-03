# API Bagdar и пакет миграций базы. Сборка: docker build -t bagdar-api backend
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore src/Bagdar.Api/Bagdar.Api.csproj \
 && dotnet publish src/Bagdar.Api/Bagdar.Api.csproj -c Release -o /app --no-restore \
 && dotnet tool restore \
 # Для сборки пакета миграций приложение поднимается без базы: значения-заглушки, настоящие передаются при запуске
 && ConnectionStrings__Bagdar="Host=build;Database=build;Username=build" Cors__Origins__0="http://build" \
    dotnet ef migrations bundle --project src/Bagdar.Infrastructure --startup-project src/Bagdar.Api \
      --configuration Release -o /app/efbundle

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Npgsql ищет libgssapi при подключении; без неё пишет ошибку в лог
RUN apt-get update && apt-get install -y --no-install-recommends libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
ENTRYPOINT ["dotnet", "Bagdar.Api.dll"]
