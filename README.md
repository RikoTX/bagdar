# Bagdar

```
Bagdar/
├── docs/       ТЗ (Bagdar-TZ.pdf) и статус выполнения (TZ-STATUS.md)
├── backend/    ASP.NET Core Web API (.NET 9), решение Bagdar.sln, проекты в src/
└── frontend/   Next.js (App Router, TypeScript, Tailwind)
```

Правила разработки: `AGENTS.md` (общие, включая обязательное обновление статусов ТЗ), `frontend/AGENTS.md`, `frontend/DESIGN.md`, `backend/AGENTS.md`.

Прогресс по ТЗ:

```powershell
node docs/tz-status.mjs
```

## Запуск

Бэкенд (http://localhost:5078, Swagger: http://localhost:5078/swagger):

```powershell
cd backend
dotnet run --project src/Bagdar.Api
```

Фронтенд (http://localhost:3000):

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
