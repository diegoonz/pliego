# Pliego

![Umbra en sus cuatro estados](docs/umbra-estados.png)

**EN** · Umbra is a pixel-art pet that lives on the Windows desktop and keeps your files, with AES-256-GCM encryption if you set a PIN. C#, .NET 10 and WPF.

Mascota de escritorio que es una carpeta secreta. Aparece y desaparece con **Ctrl+Alt+M**, se queda con los
archivos que le sueltas y los enseña en un panel.

## Compilar y ejecutar

Hace falta el SDK de .NET 10 en Windows.

```
dotnet run --project src/Pliego      # para desarrollar
dotnet test tests/Pliego.Tests       # pruebas
publicar.cmd                         # genera publicado\Pliego.exe
```

Para el día a día usa `publicado\Pliego.exe`. "Arrancar con Windows" apunta al `.exe` desde el que lo marcas,
así que márcalo desde el publicado y no muevas la carpeta después.

Para probar sin tocar tus archivos: `Pliego.exe --datos C:\ruta\de\pruebas --mostrar`.

## Cómo se usa

| Quiero | Hago |
|---|---|
| Que aparezca o se vaya | Ctrl+Alt+M, o clic en el icono de la bandeja |
| Que viva en el escritorio, detrás de las ventanas | Menú → «Vivir en el escritorio» (viene activado) |
| Guardar un archivo o una carpeta | Arrastrarlo encima de Umbra |
| Ver lo guardado | Clic en Pliego |
| Abrir uno | Doble clic en el panel |
| Sacar una copia | Arrastrarlo del panel a una carpeta, o "Sacar a…" |
| Borrar | Supr o "Borrar" (va a la papelera) |
| Opciones | Clic derecho en Pliego o en el icono de la bandeja |

El icono puede estar escondido en la flecha `^` de la barra de tareas.

## Modo escritorio

Con «Vivir en el escritorio» activado, Pliego está siempre en su sitio, como si fuera parte del fondo:
cualquier ventana que abras queda por delante. Se ve al minimizarlo todo o con **Win+D**.
Ctrl+Alt+M sigue sirviendo para esconderlo del todo.

## Programas

La pestaña **Programas** del panel guarda accesos en dos bloques: *Diario y ocio* y *Trabajo*. Clic para abrir,
clic derecho para cambiar de bloque o quitar, y **Añadir programa…** para una app instalada o una web.

Pliego no mueve ni desinstala nada. Para que no se vean fuera, desancla tú el icono de la barra de tareas
(clic derecho → Desanclar). Siguen saliendo en el menú Inicio: es esconder, no proteger.

La lista está en `programas.json` y es propia de cada equipo; las apps que no estén instaladas no se muestran.

## Dónde está todo

`%USERPROFILE%\MascotaCarpeta\` (carpeta oculta):

| | |
|---|---|
| `config.json` | Atajo, tamaño, carpeta, mover o copiar, minutos para bloquear y dormir |
| `guardado\` | Archivos sin cifrar |
| `cifrado\` | Archivos cifrados (`.plg`) |
| `temporal\` | Copias descifradas para abrir; se borran al bloquear |
| `boveda.json` y `.bak` | Clave maestra protegida y su copia (**sin ellos no se descifra nada**) |
| `recordatorios.json`, `avisos\` | Avisos |

`config.json` se edita con la app cerrada. `RutaCarpeta` cambia dónde se guardan los archivos
(se crean dentro `guardado\` y `cifrado\`); los que ya hubiera no se mueven solos.

## Avisos desde tus scripts

Cualquier `.txt` que aparezca en `avisos\` sale en el bocadillo de Pliego y se borra:

```powershell
Set-Content "$env:USERPROFILE\MascotaCarpeta\avisos\copia.txt" "La copia de seguridad ha terminado" -Encoding utf8
```

## Qué protege y qué no

- **Sin PIN** no hay seguridad: la carpeta solo está oculta.
- **Con PIN** (6 a 12 cifras), los archivos y sus nombres van cifrados con AES-256-GCM. La clave maestra se protege con el PIN
  (PBKDF2) y con DPAPI, que la ata a tu cuenta de Windows.
- Guarda la **clave de recuperación** fuera del PC. Sin ella, reinstalar Windows o perder el PIN es perder los archivos.
- Con la carpeta abierta, o mientras tienes un archivo abierto, hay una copia sin cifrar en `temporal\`.
- Los archivos abiertos desde lo cifrado van en solo lectura: para cambiarlos, sácalos y vuelve a guardarlos.
- Lo que se movió o se descifró antes puede quedar en el disco hasta que se sobrescriba.
- No protege de un programa malicioso que se ejecute con tu usuario.
- Haz copia de seguridad de lo importante: esto no es una copia, es el único ejemplar.

## Limitaciones

- No guarda carpetas con enlaces simbólicos o «junctions» dentro (para no perder nada al quitar el original).
- Una carpeta cifrada se abre descifrada en `temporal\` y en solo lectura: para cambiarla, sácala con «Sacar a…».
- No se ve sobre juegos en pantalla completa exclusiva.
- No admite arrastrar desde programas que se ejecutan como administrador.
- Abrir o sacar un archivo cifrado muy grande congela el panel unos segundos mientras se descifra.
- La espera tras fallar el PIN solo frena a curiosos; usa un PIN largo.

---

Desarrollado con ayuda de IA (Claude Code) · Built with AI assistance (Claude Code).
