@echo off
title ASH Inventory Management
echo Starting Applied Software House Inventory Management System...
echo.
dotnet --version >nul 2>&1
if errorlevel 1 (
    echo .NET 8 SDK is not installed.
    echo Please install .NET 8 SDK and run this file again.
    pause
    exit /b 1
)
dotnet run --launch-profile http
pause
