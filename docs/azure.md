# Azure: розгортання AzureCinemaHub

Це інструкція, а не підтвердження виконаного розгортання. Для запуску потрібні активна підписка, дозволи та підтверджені витрати. Локальні SQL Server і Azurite не підтверджують роботу Azure SQL, Managed Identity, Azure Blob Storage або Application Insights. Не створюйте платні ресурси без погодження.

## 1. Квоти, витрати та підготовка

1. Відкрийте **Subscriptions** в [Azure Portal](https://portal.azure.com/). Перевірте активну підписку й доступність потрібного стека .NET. Для окремого навчального Web App можна вибрати **Free F1**, якщо він доступний; не підмінюйте його платним планом.
2. Для Azure SQL Database виберіть [free tier](https://learn.microsoft.com/azure/azure-sql/database/free-tier), якщо пропозиція показана у вашій підписці. Щоб не погоджувати платне перевищення, виберіть **AutoPause** після вичерпання безкоштовного обсягу, а не продовження за оплату. Зокрема, Azure for Students **Starter** не сумісний із цією пропозицією.
3. F1 не робить безкоштовним увесь сайт. Окремо перевірте ціни [Blob Storage](https://azure.microsoft.com/pricing/details/storage/blobs/) (файли, операції та трафік відео), [Azure Monitor](https://azure.microsoft.com/pricing/details/monitor/) (надходження й утримання телеметрії) та, якщо використовуєте, [Key Vault](https://azure.microsoft.com/pricing/details/key-vault/). Застосуйте бюджет і сповіщення, але не вважайте їх жорстким лімітом витрат.
4. Розміщуйте лише власні короткі демонстраційні відео, дозволені до поширення. Облікові дані не зберігайте в Git, чаті, опублікованому контейнері, журналах або скриншотах.

Як альтернатива ручному створенню, [повний шаблон Bicep](infra/cinema.bicep) описує Web App Linux B1, SQL General Purpose Serverless, Storage, Application Insights, Log Analytics та ролі Blob. **Ці SKU можуть бути платними.** Використовуйте лише `what-if` до погодження витрат; це не шаблон безкоштовного тарифу. Приклад для вже створеної навчальної групи:

```powershell
az deployment group what-if --resource-group '<resource-group>' --template-file ./docs/infra/cinema.bicep --parameters prefix='<lowercase-prefix>' sqlAdminObjectId='<entra-object-id>' sqlAdminLogin='<entra-admin-login>'
```

Шаблон не відкриває SQL Firewall, не створює користувача в SQL та не задає паролі входу. Виконайте необхідні кроки вручну після погодженого створення ресурсів. Не застосовуйте ролі другим шаблоном, якщо повний шаблон уже їх призначив.

Створіть окрему навчальну Resource Group. Потрібні Web App (Code/Linux), Azure SQL Database, Storage Account та Application Insights. У Web App увімкніть **HTTPS Only** й **Identity → System assigned**; запишіть Object/Principal ID цієї ідентичності для призначення ролей. Якщо зовнішній доступ до вебсайту не потрібний, обмежте його App Service Access Restrictions або Azure Authentication за погодженням.

## 2. Azure SQL без пароля в застосунку

1. Налаштуйте адміністратора Microsoft Entra для SQL logical server. Створіть цільову БД. У мережевому доступі до публічного SQL endpoint дозволяйте лише безпечні потрібні адреси: відповідні вихідні IP Web App та IP машини розгортання на час міграції. Не відкривайте всі служби Azure заради зручності. Приватний endpoint і VNet вимагають сумісного плану й окремої перевірки.
2. Підключіться до **цільової бази** від імені окремої ідентичності розгортання з дозволом DDL. Застосуйте [SQL-скрипт міграції](sql/initial.sql) із репозиторію через SSMS, VS Code SQL або `sqlcmd` з Microsoft Entra. У хмарі не запускайте міграцію від імені застосунку.
3. В тій самій базі під адміністратором Entra додайте системну ідентичність Web App. Для окремої навчальної БД надайте доступ тільки до таблиць застосунку та операцій, які потрібні у робочому режимі. Не використовуйте `db_owner`:

```sql
CREATE USER [<web-app-system-identity-name>] FROM EXTERNAL PROVIDER;
GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.Movies TO [<web-app-system-identity-name>];
GRANT SELECT, INSERT, DELETE ON OBJECT::dbo.BlobCleanups TO [<web-app-system-identity-name>];
```

4. Встановіть **App Service → Environment variables → App settings**:

```text
ConnectionStrings__Cinema=Server=tcp:<server>.database.windows.net,1433;Database=<database>;Authentication=Active Directory Managed Identity;Encrypt=True;TrustServerCertificate=False;
```

Це з'єднання з системною ідентичністю, без логіна/пароля БД. Ключ має бути саме `ConnectionStrings__Cinema` в **App settings**, він мапиться на `ConnectionStrings:Cinema`. [Керована ідентичність + Azure SQL](https://learn.microsoft.com/azure/app-service/tutorial-connect-msi-sql-database).

## 3. Приватний контейнер відео та короткоживучий SAS

1. Створіть Storage Account і наперед створіть контейнер **movies** з рівнем доступу **Private (no anonymous access)**. Не вмикайте анонімний Blob-доступ. Для окремого акаунта, який використовується лише через Entra та user delegation SAS, вимкніть Shared Key, залиште тільки HTTPS.
2. Призначте **Storage Blob Data Contributor** системній Managed Identity Web App **лише на контейнер `movies`**. Це дозволяє запис адміністративних завантажень і доступ до blobs у межах контейнера, не надаючи прав до решти контейнерів.
3. Тій самій ідентичності призначте **Storage Blob Delegator** **на Storage Account**. Дія `generateUserDelegationKey` виконується на рівні акаунта: роль рівня контейнера окремо не дає ключ делегування. Delegator не надає читання/запис даних інших контейнерів. Не видавайте Owner, права керувати ключами акаунта або Data Contributor на весь акаунт. [Рівні SAS-ролей](https://learn.microsoft.com/azure/storage/blobs/storage-blob-user-delegation-sas-create-cli) · [відключення Shared Key](https://learn.microsoft.com/azure/storage/common/shared-key-authorization-prevent).
4. У Web App встановіть `Blob__ServiceUri=https://<account>.blob.core.windows.net/` (не URL контейнера, не SAS, не access key). У хмарному режимі не встановлюйте локальний рядок Azurite.
5. Браузер глядача відкриває сам Blob endpoint зі службовим короткоживучим **user delegation SAS** лише на конкретний blob для читання. Публічно доступна мережна адреса не робить контент анонімним, але правила мережі мають пропускати і Web App, і дозволені браузери глядачів. SAS не обходить firewall/private endpoints. Сам SAS тимчасово надає доступ тому, хто ним володіє: не копіюйте URL з плеєра в чат, журнали чи скриншоти. Подавайте глядачеві нову сторінку відтворення, якщо старий URL прострочений.

Додатковий [зразок Bicep](infra/blob-rbac.bicep) лише призначає ці дві ролі **наявним** ресурсам і не створює Storage чи контейнер. Якщо ролі вже призначені вручну, не застосовуйте шаблон повторно. Для попереднього перегляду (з дозволу адміністратора):

```powershell
az deployment group what-if --resource-group '<storage-resource-group>' --template-file ./docs/infra/blob-rbac.bicep --parameters storageAccountName='<storage-account>' webAppPrincipalId='<managed-identity-object-id>'
```

Перед застосуванням перевірте обсяг обох призначень; попередній перегляд не підтверджує наявності ресурсів або доступу на рівні даних.

## 4. Вхід, Application Insights і публікація

Встановіть у **App settings**:

| Ключ | Значення |
| --- | --- |
| `Cinema__AdminPassword` | Унікальний випадковий пароль адміністратора (мінімум 16 символів). Дає роль для завантаження. |
| `Cinema__ViewerPassword` | Інший випадковий пароль глядача (мінімум 16 символів). Не дає право завантаження. |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | Рядок підключення з Overview власного Application Insights; вводьте тільки в захищені налаштування. |

Каталог метаданих доступний без входу, відтворення вимагає входу глядача або адміністратора, а завантаження дозволене тільки адміністратору. Спільні навчальні паролі не заміняють індивідуальні акаунти в production. Не встановлюйте `Development` у хмарі; після тестування змініть тимчасові паролі або видаліть застосунок.

За наявності погодженого бюджету можна замість значень встановити [App Service Key Vault references](https://learn.microsoft.com/azure/app-service/app-service-key-vault-references), наприклад `@Microsoft.KeyVault(SecretUri=https://<vault>.vault.azure.net/secrets/cinema-admin-password)`. Для окремого Vault системній ідентичності потрібна роль **Key Vault Secrets User** із доступом до потрібних секретів. Переконайтеся, що статус посилання **Resolved**. Паролі й рядок Insights не розміщуйте у файлі deployment або аргументах CLI.

Виконайте з кореня репозиторію в PowerShell після налаштування ресурсів:

```powershell
az login
az account list --query "[?state=='Enabled'].{name:name,id:id}" -o table
az account set --subscription '<active-subscription-id>'
dotnet publish ./src/AzureCinemaHub/AzureCinemaHub.csproj -c Release -o ./publish
Compress-Archive -Path ./publish/* -DestinationPath ./azurecinemahub.zip -Force
az webapp deploy --resource-group '<resource-group>' --name '<app-name>' --src-path ./azurecinemahub.zip --type zip
```

Якщо активної підписки немає або Azure відхилив потрібний тариф, не запускайте розгортання. Перевіряйте саме [інструкцію App Service для встановленої версії .NET](https://learn.microsoft.com/azure/app-service/app-service-web-get-started-dotnet), бо доступність стека залежить від регіону та плану. Не вмикайте App Service auto-instrumentation поверх підключеної в коді телеметрії без окремої потреби.

## 5. Перевірка з доказами

- Відкрийте HTTPS-адресу з **Web App → Overview**. Каталог відкривається, але без входу відео недоступне. Глядач може відтворювати, не може завантажувати. Адміністратор може завантажити безпечний короткий демонстраційний MP4.
- Перевірте той самий запис після оновлення сторінки: SQL зберігає метадані, blob зберігає відео. Перемістіть позицію відтворення, щоб перевірити запити до діапазону відео. Не показуйте заголовки, query string і секретні App Settings.
- В Application Insights відкрийте **Logs**. Після перевірки задайте час останньої години і перевірте, що в ресурсі надходять дані. Схема таблиць залежить від контексту: `requests` / `traces` у компоненті Application Insights та `AppRequests` / `AppTraces` у Log Analytics workspace. Приклад запиту без повного URL:

```kusto
requests
| where timestamp > ago(1h)
| project timestamp, name, resultCode, success
| order by timestamp desc
```

Для перевірки навчального журналу в компоненті Application Insights:

```kusto
traces
| where timestamp > ago(1h)
| where tostring(customDimensions.CategoryName) startswith "AzureCinemaHub"
| where message startswith "Завантажено новий фільм:" or severityLevel in (2, 3)
| project timestamp, severityLevel, message
| order by timestamp desc
```

Для рівня **Information** (1) переконайтеся, що налаштування telemetry logger не відсікають повідомлення цільової категорії. Рівні 2 і 3 відповідають Warning та Error; звірте події зі своїм тестом, не експортуйте журнал цілком. Періодичні фонові SQL-запити можуть перешкоджати serverless auto-pause: перевіряйте використання квоти та зупиніть Web App після короткої демонстрації.

Знімок із хмари має показувати перевірений результат або безпечні метадані ролі/ресурсу, не пароль, ключ, SAS, рядок підключення, приватний медіафайл або непотрібні ідентифікатори. [Телеметрія App Service](https://learn.microsoft.com/azure/app-service/monitor-app-service). Після демонстрації за погодженням видаліть **лише свої** навчальні ресурси або вимкніть непотрібні можливості. Очікування після невдалого запиту не є доказом успішного розгортання.
