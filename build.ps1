msbuild source/LenovoController.sln /p:Configuration=Release /m /verbosity:normal /p:WarningLevel=0
Rename-Item -Path "source/bin/Release" -NewName "LenovoController-Next"
Compress-Archive -Path "source/bin/LenovoController-Next" -DestinationPath LenovoController-Next.zip