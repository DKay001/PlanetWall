@echo off
setlocal
rem ============================================================
rem  编译 布谷壁纸（PlanetWall）
rem  双击本文件即可生成 PlanetWall.exe
rem  无需安装任何开发环境：使用 Windows 自带的 .NET Framework 编译器
rem ============================================================

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"

if not exist "%CSC%" (
    echo [错误] 未找到 .NET Framework 编译器 csc.exe
    echo 请在"启用或关闭 Windows 功能"里确认已启用 .NET Framework 3.5/4.x
    pause
    exit /b 1
)

echo 正在编译...
"%CSC%" /nologo /target:winexe /optimize+ /out:PlanetWall.exe ^
    /win32manifest:app.manifest ^
    /win32icon:icon.ico ^
    /resource:icon.png ^
    /resource:icon_transparent.png ^
    /r:System.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
    PlanetWall.cs

if errorlevel 1 (
    echo.
    echo [编译失败] 请把上面的错误信息反馈回来。
    pause
    exit /b 1
)

echo.
echo [编译成功] 已生成 PlanetWall.exe
echo 运行方式：右键 PlanetWall.exe → 以管理员身份运行
pause
