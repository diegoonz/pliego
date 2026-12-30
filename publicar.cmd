@echo off
rem Genera el programa en la carpeta "publicado".
rem Si Pliego esta abierto, tiene bloqueado Pliego.dll y no se puede sustituir: se ofrece cerrarlo.
cd /d "%~dp0"

tasklist /fi "imagename eq Pliego.exe" | find /i "Pliego.exe" >nul
if not errorlevel 1 (
    echo Pliego esta abierto y bloquea los archivos de "publicado".
    choice /c SN /m "Cerrarlo ahora"
    if errorlevel 2 (
        echo Cierralo tu ^(clic derecho en su icono de la bandeja ^> Salir^) y vuelve a ejecutar esto.
        pause
        exit /b 1
    )
    taskkill /im Pliego.exe /f >nul
    rem Un segundo para que Windows suelte los archivos
    timeout /t 1 /nobreak >nul
)

dotnet publish src\Pliego -c Release -o publicado
if errorlevel 1 (
    echo.
    echo No se ha podido publicar. Mira el primer error en rojo de arriba.
) else (
    echo.
    echo Listo: publicado\Pliego.exe
    choice /c SN /m "Abrir Pliego ya"
    if not errorlevel 2 start "" "publicado\Pliego.exe"
)
pause
