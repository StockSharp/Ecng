# Ecng cloud backup providers

Bring the AWS, Azure, MEGA and Yandex backup implementations into one .NET application. This package is useful when the storage destination is chosen in application settings.

```shell
dotnet add package Ecng.Backup.All
```

## Switch backup destinations

Keep the backup workflow behind `IBackupService`. Select the provider for the configured destination when the application starts and supply its credentials through your secret store.

Before scheduling a backup, upload a small test file, restore it to a new location and compare the bytes. Applications with a fixed destination can reference its provider directly.

[Source](https://github.com/StockSharp/Ecng/tree/master/Backup.All) · [Ecng.Backup](https://www.nuget.org/packages/Ecng.Backup) · [Ecng.Backup.AWS](https://www.nuget.org/packages/Ecng.Backup.AWS) · [Ecng.Backup.Azure](https://www.nuget.org/packages/Ecng.Backup.Azure) · [Ecng.Backup.Mega](https://www.nuget.org/packages/Ecng.Backup.Mega) · [Ecng.Backup.Yandex](https://www.nuget.org/packages/Ecng.Backup.Yandex)
