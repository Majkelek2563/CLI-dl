@echo off
setlocal

where py >nul 2>nul
if errorlevel 1 (
    echo Python was not found.
    echo Install Python 3.10 or newer from https://www.python.org/downloads/
    echo Enable "Add Python to PATH" during installation, then run this file again.
    exit /b 1
)

echo Installing CLI-dl and yt-dlp...
py -m pip install .
if errorlevel 1 (
    echo.
    echo CLI-dl installation failed. Review the error above and try again.
    exit /b 1
)

echo.
where clidl >nul 2>nul
if errorlevel 1 (
    echo CLI-dl was installed, but the Python Scripts folder is not on PATH.
    echo Follow the pipx instructions in README.md to add the clidl command.
    exit /b 0
)

echo CLI-dl is installed. Open CMD and type: clidl
