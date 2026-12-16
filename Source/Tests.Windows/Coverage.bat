dotnet run -- --coverage --coverage-output-format xml --coverage-output coverage.xml
reportgenerator -reports:D:\Source\BleCommands\Source\Tests.Windows\bin\Debug\net10.0-windows10.0.19041.0\TestResults\coverage.xml -targetdir:D:\Dev\TestsCoverage
start D:\Dev\TestsCoverage\index.html
pause
