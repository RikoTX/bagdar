# Bagdar

```
Bagdar/
├── docs/       ТЗ (Bagdar-TZ.pdf) и статус выполнения (TZ-STATUS.md)
├── backend/    ASP.NET Core Web API (.NET 10), решение Bagdar.sln, проекты в src/
├── frontend/   Next.js (App Router, TypeScript, Tailwind)
└── deploy/     запуск на сервере: compose.yml, nginx-bagdar.conf, .env.example
```

Правила разработки: `AGENTS.md` (общие, включая обязательное обновление статусов ТЗ), `frontend/AGENTS.md`, `frontend/DESIGN.md`, `backend/AGENTS.md`.

В бизнесе пять профессий: предприниматель, менеджер, маркетолог, таргетолог и продавец. У каждой своё меню и свои права. Кто что видит — раздел «Профессии» в `AGENTS.md`.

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

### 2. Настройки бэкенда (один раз)

Все настройки и секреты — в том же `.env` в корне репозитория. Бэкенд читает его сам при запуске. В `ConnectionStrings__Bagdar` впишите тот же пароль, что в `POSTGRES_PASSWORD`. Ключи WhatsApp можно оставить пустыми — канал будет выключен.

`.env` не коммитится. На сервере — тот же файл рядом с `docker-compose.yml` или те же переменные в окружении сервера: переменные окружения главнее файла.

### 3. Миграции

```powershell
cd backend
dotnet tool restore
dotnet ef database update --project src/Bagdar.Infrastructure --startup-project src/Bagdar.Api
```

Готовых учёток нет: первый бизнес и владелец (предприниматель) создаются на странице http://localhost:3000/register. Сотрудников он добавляет в разделе «Пользователи» и выбирает каждому профессию.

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

### 6. WhatsApp (по желанию)

Без ключей WhatsApp API работает, канал просто выключен. Чтобы подключить:

1. В Meta (developers.facebook.com) — приложение Business с продуктом WhatsApp, тестовый номер, свой телефон в списке получателей, постоянный токен системного пользователя (`whatsapp_business_messaging`, `whatsapp_business_management`) и секрет приложения.
2. Впишите ключи в `.env` в корне репозитория. Verify token придумайте сами:
   ```
   WhatsApp__AccessToken=<постоянный токен>
   WhatsApp__AppSecret=<секрет приложения>
   WhatsApp__VerifyToken=<любая длинная строка>
   ```
   Перезапустите бэкенд.
3. Туннель, чтобы Meta достучалась до локального сервера:
   ```powershell
   winget install --id Cloudflare.cloudflared
   cloudflared tunnel --url http://localhost:5078
   ```
   Он напечатает адрес `https://….trycloudflare.com` (меняется при каждом запуске).
4. В Meta: WhatsApp → Конфигурация → Webhook. URL — `https://….trycloudflare.com/api/v1/webhooks/whatsapp`, токен подтверждения — ваш VerifyToken. Подпишитесь на поле `messages`.
5. В Bagdar войдите владельцем → Настройки → Каналы → введите Phone number ID → «Подключить номер».
6. Напишите на тестовый номер со своего телефона — сообщение появится во Входящих, лид — в мини-CRM.

Для боевого номера Meta требует подтверждения компании: документы ИП или ТОО.

### 7. Telegram

Работает без документов и без серверных ключей: у каждого бизнеса свой бот.

1. В Telegram откройте @BotFather, отправьте `/newbot`, придумайте название и имя бота, которое заканчивается на `bot`. BotFather пришлёт токен.
2. В Bagdar войдите владельцем → Настройки → Каналы → Telegram → вставьте токен → «Подключить бота». Токен хранится в базе зашифрованным.
3. Напишите боту со своего телефона — сообщение появится во Входящих, лид — в мини-CRM, агент подготовит ответ.

Как сервер получает сообщения:

- Локально и без публичного адреса — сам забирает их у Telegram (getUpdates). Туннель не нужен.
- На сервере задайте в `.env` публичный HTTPS-адрес API: `Telegram__WebhookBaseUrl=https://api.example.kz`. Тогда Telegram присылает сообщения вебхуком на `/api/v1/webhooks/telegram/{secret}`, адрес регистрируется сам при подключении бота и при старте API.

Один бот не может одновременно работать на двух серверах: если тот же бот подключён и локально, и на сервере, Telegram отдаст сообщения только одному из них.

## Настройки

- Адрес API для фронта: `frontend/.env.local`, переменная `NEXT_PUBLIC_API_URL`.
- Разрешённые источники CORS: `backend/src/Bagdar.Api/appsettings.Development.json`, ключ `Cors:Origins`.
  - На сервере задаются переменными окружения `Cors__Origins__0`, `Cors__Origins__1` и так далее.
  - Без этой настройки API не запустится.
