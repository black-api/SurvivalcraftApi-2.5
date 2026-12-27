@echo off
chcp 65001
setlocal enabledelayedexpansion

echo 请输入要发布的版本号:
set /p version=
echo 请输入 CNB 的 Push Token:
set /p token=

set baseDirectory=nupkgs
set packages=Comms Engine EntitySystem Survivalcraft

for %%p in (%packages%) do (
    set path=%baseDirectory%/SurvivalcraftAPI.%%p.%version%.nupkg
    if exist "!path!" (
        echo 开始上传 !path!
        dotnet nuget push "package=@!path!" --source SurvivalcraftApiCNB -k %token%
    ) else (
        echo 未找到 !path!
    )
)

endlocal
@pause