# Bagdar

```
Bagdar/
├── docs/       ТЗ (Bagdar-TZ.pdf) и статус выполнения (TZ-STATUS.md)
├── backend/    ASP.NET Core Web API (.NET 10), решение Bagdar.sln, проекты в src/
└── frontend/   Next.js (App Router, TypeScript, Tailwind)
```

Правила разработки: `AGENTS.md` (общие, включая обязательное обновление статусов ТЗ), `frontend/AGENTS.md`, `frontend/DESIGN.md`, `backend/AGENTS.md`.

Прогресс по ТЗ:

```powershell
node docs/tz-status.mjs
```

## Запуск

### 1. База данных (Docker)

PostgreSQL 17 с pgvector. Нужен запущенный Docker Desktop.

```powershell
copy .env.example .env
```

В `.env` задайте `POSTGRES_PASSWORD`. Порт в примере — `5433`, потому что `5432` часто занят локальным PostgreSQL.

```powershell
docker compose up -d
```

### 2. Секреты бэкенда (один раз)

Строка подключения хранится в user-secrets, не в репозитории. Значения берутся из вашего `.env`:

```powershell
cd backend/src/Bagdar.Api
dotnet user-secrets set "ConnectionStrings:Bagdar" "Host=localhost;Port=5433;Database=bagdar;Username=bagdar;Password=<POSTGRES_PASSWORD>"
```

### 3. Миграции

```powershell
cd backend
dotnet tool restore
dotnet ef database update --project src/Bagdar.Infrastructure --startup-project src/Bagdar.Api
```

Готовых учёток нет: первый бизнес и владелец создаются на странице http://localhost:3000/register.

Новая миграция после изменения модели:

```powershell
cd backend
dotnet ef migrations add <Name> --project src/Bagdar.Infrastructure --startup-project src/Bagdar.Api --output-dir Persistence/Migrations
```

### 4. Бэкенд

http://localhost:5078, Swagger: http://localhost:5078/swagger

```powershell
cd backend
dotnet run --project src/Bagdar.Api
```

### Тесты бэкенда

```powershell
cd backend
dotnet test
```

### 5. Фронтенд

http://localhost:3000, регистрация: http://localhost:3000/register, вход: http://localhost:3000/login

```powershell
cd frontend
copy .env.example .env.local
npm install
npm run dev
```

## Настройки

- Адрес API для фронта: `frontend/.env.local`, переменная `NEXT_PUBLIC_API_URL`.
- Разрешённые источники CORS: `backend/src/Bagdar.Api/appsettings.Development.json`, ключ `Cors:Origins`.
  - На сервере задаются переменными окружения `Cors__Origins__0`, `Cors__Origins__1` и так далее.
  - Без этой настройки API не запустится.
