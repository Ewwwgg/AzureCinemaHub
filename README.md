# AzureCinemaHub

Екзаменаційний проєкт IT STEP: кінотеатр з каталогом, захищеним відтворенням та адмініструванням. ASP.NET Core MVC · .NET 8 · EF Core · Microsoft SQL Server / Azure SQL · Azure Blob Storage · Application Insights.

## Що є у застосунку

- Головна сторінка, каталог, пошук за назвою, сторінка фільму та адаптивний HTML5-плеєр.
- Анонімний користувач бачить метадані каталогу. Глядач може дивитися відео, адміністратор також додає, редагує та видаляє фільми. Зміни виконуються лише через POST із перевіркою CSRF.
- SQL зберігає `Movie(Id, Title, Description, BlobFileName, CreatedAt)`; ролики лежать у приватному `movies`. Файл завантажується під випадковим системним іменем, без перезапису; сервер обмежує розмір 50 МіБ і перевіряє структуру MP4. Для відтворення рекомендується H.264/AAC.
- `IBlobService` / `BlobService` інкапсулюють доступ до Blob Storage. Лише авторизований плеєр отримує URL одного об'єкта з `sp=r`, `sr=b` і різницею `se − st = 120 хвилин`. У хмарі SAS підписується через Managed Identity і працює лише по HTTPS.
- Видалення запису й додавання задачі очищення відбуваються в одній SQL-транзакції. Застосунок одразу намагається видалити Blob, а якщо сховище недоступне, повторить із SQL-черги. Уже видані посилання можуть діяти до завершення строку або фактичного видалення Blob. SAS є токеном пред'явника, його не слід пересилати.
- `ILogger`: успішне завантаження, спроба відкриття відсутнього фільму та помилки сховища. У хмарі використовується `Microsoft.ApplicationInsights.AspNetCore`. Секрети, SAS URL і тіла відповідей сховища не записуються. Локально використовуються журнали консолі.

## Локальний запуск

Потрібен SDK .NET 8 і Docker Compose або наявні Microsoft SQL Server та Azurite. SQL Server Developer дозволений для розробки й тестів. Команди нижче для PowerShell. Значення паролів вводьте локально, не зберігайте їх у Git і не вставляйте у звіт.

```powershell
$env:CINEMA_SQL_PASSWORD = Read-Host 'Пароль локального SQL Server (складний, лише для тесту)'
docker compose up -d
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://127.0.0.1:5078'
$env:Blob__UseAzurite = 'true'
$env:Cinema__MigrateOnStartup = 'true'
$env:ConnectionStrings__Cinema = "Server=127.0.0.1,1433;Database=AzureCinemaHub;User ID=sa;Password=${env:CINEMA_SQL_PASSWORD};Encrypt=True;TrustServerCertificate=True"
$env:Cinema__AdminPassword = Read-Host 'Окремий пароль адміністратора (від 16 символів)'
$env:Cinema__ViewerPassword = Read-Host 'Інший пароль глядача (від 16 символів)'
dotnet restore src/AzureCinemaHub --locked-mode
dotnet run --project src/AzureCinemaHub --no-launch-profile
```

Дочекайтеся запуску SQL Server перед першим стартом. Відкрийте `http://127.0.0.1:5078`. Локальний процес створить приватний контейнер і застосує EF-міграцію. Далі ввійдіть як адміністратор і через «Додати фільм» завантажте один або кілька власних роликів із папки [demos](demos/README.md). Необов'язкову строку Azurite можна передати змінною `Blob__ConnectionString`; мережевий Azure URI для цього режиму заборонений. Локальний HTTP і довіра до самопідписаного SQL-сертифіката не призначені для хмари.

Зупинка без видалення даних: `docker compose stop`. Усі дані демонстрації залишаються в томах.

## Архітектура та Azure

```text
Браузер → MVC → EF Core → SQL Server / Azure SQL
             → IBlobService → приватний контейнер movies
Браузер → короткочасний Read SAS → MP4 / Range
ILogger → консоль або Application Insights
```

- [Інструкція розгортання й KQL](docs/azure.md)
- [SQL-скрипт EF Core](docs/sql/initial.sql)
- [Результати перевірок](docs/verification.md) і [локальні знімки](Screenshots/README.md)
- [Bicep: інфраструктура кінотеатру](docs/infra/cinema.bicep) та [окремі ролі Blob](docs/infra/blob-rbac.bicep)
- `/health/live` перевіряє процес, `/health/ready` також доступ до SQL та стан контейнера.

Реальне розгортання в Azure й надходження подій у хмарний Application Insights не підтверджено; ресурси не створювалися. Azurite перевіряє локальний service SAS; хмарний user-delegation SAS підписується Managed Identity і потребує окремої перевірки в активній підписці.

## Межі навчальної реалізації

Вхід використовує два окремі паролі на ролі, серверні cookie і ліміт спроб. Для публічного продакшну замініть рольові паролі на Microsoft Entra ID / ASP.NET Core Identity, налаштуйте спільні ключі Data Protection для кількох інстансів і окремі права на адміністрування. Для довготривалого сховища роликів потрібні квоти та періодична звірка об'єктів з SQL: при збої після успішного завантаження, коли SQL теж недоступний, нереферентний Blob може потребувати ручної звірки. Не видаляйте все за префіксом; спочатку підтвердьте відсутність конкретного імені в `dbo.Movies`.
