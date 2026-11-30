# D. Méndez Empanadas

Aplicación de pedidos de empanadas con menú, carrito, promociones, administración y seguimiento. Usa ASP.NET Core en .NET 10, Entity Framework Core, SQLite, HTML, CSS, JavaScript, Bootstrap y xUnit. Requiere el SDK de .NET 10.

## Desarrollo local

Desde la raíz del repositorio, restaura la solución y genera el hash administrativo. El generador solicita una contraseña de 12 a 256 caracteres sin mostrarla en pantalla.

```powershell
dotnet restore D_Mendez_Empanadas.slnx
dotnet build D_Mendez_Empanadas.slnx --no-restore
$adminHash = dotnet run --project D_Mendez_Empanadas.Web --no-build --no-launch-profile -- --hash-administrator
dotnet user-secrets set "Sales:AdministratorName" "<usuario-local>" --project D_Mendez_Empanadas.Web
dotnet user-secrets set "Sales:AdministratorPasswordHash" "$adminHash" --project D_Mendez_Empanadas.Web
Remove-Variable adminHash
dotnet run --project D_Mendez_Empanadas.Web --launch-profile http
```

La [tienda](http://localhost:5028/), la [administración](http://localhost:5028/?view=login) y el [documento OpenAPI](http://localhost:5028/openapi/v1.json) están disponibles en el perfil local. User Secrets conserva la configuración administrativa fuera del repositorio y la carga automáticamente en Development.

SQLite crea por defecto `mendez-sales-development.db` en la raíz del proyecto Web. Puedes cambiar la ruta con `dotnet user-secrets set "ConnectionStrings:Sales" "Data Source=<ruta-local>" --project D_Mendez_Empanadas.Web`. Para usar un almacén temporal, configura `Sales:Storage` en `InMemory` mediante User Secrets. El catálogo incluido y la entrega de RD$100.00 son datos de demostración.

## Configuración por ambiente

| Variable de ambiente | Uso |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Development`, `Test` o `Production`. El perfil local elige Development. |
| `Sales__Storage` | `Sqlite` o `InMemory`. Production exige `Sqlite`. |
| `ConnectionStrings__Sales` | Cadena SQLite con una ruta a un archivo persistente. Obligatoria en Production. Usa un archivo diferente por ambiente. |
| `Sales__AdministratorName` | Usuario administrativo. |
| `Sales__AdministratorPasswordHash` | Hash generado por la aplicación. Obligatorio junto con el usuario en Production. |
| `Sales__DeliveryFee` | Costo de entrega en DOP. Production exige un importe explícito. |
| `Sales__Currency` | `DOP`, mostrado como RD$. |
| `Sales__TimeZone` | `America/Santo_Domingo`. |
| `Sales__DemoCatalog` | Habilita la carga inicial de datos de demostración exclusivamente en Development. |
| `Sales__TestPayments` | Habilita el proveedor de prueba exclusivamente en Development y Test. |
| `Sales__DatabaseName` | Nombre del almacén cuando se utiliza InMemory. |

En Production configura las credenciales y la cadena SQLite mediante variables de ambiente, sirve la aplicación por HTTPS y utiliza un catálogo comercial en una base propia. El pago al recibir está disponible. El pago en línea queda deshabilitado hasta integrar una pasarela real. El proveedor de prueba permite aprobación, rechazo y espera en Development y Test.

## Pruebas

```powershell
dotnet restore D_Mendez_Empanadas.slnx
dotnet build D_Mendez_Empanadas.slnx --no-restore
dotnet test D_Mendez_Empanadas.slnx --no-build --no-restore
```

Las pruebas usan credenciales temporales y almacenes aislados. Los casos relacionales utilizan archivos SQLite temporales.
