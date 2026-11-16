# 仓库工作约定

## 构建

- 每次构建都必须从仓库根目录运行 `./build.ps1`，以根目录的 `build.ps1` 作为唯一构建入口。
- 不要绕过脚本直接使用 `dotnet build`，也不要使用会隐式构建的 `dotnet run`；需要运行测试时，先通过 `./build.ps1` 构建，再运行 `dotnet ./.build/AG2.Tests.dll`。
- 构建产物统一输出到根目录 `.build`，编辑器入口为 `.build/AG2.Editor.exe`。
- 如遇文件占用、权限或依赖恢复问题，应解决后重新运行 `./build.ps1`，不要改用其他输出目录或构建命令。
