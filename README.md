# CitlaliKeys

**[下载 Windows 单文件版 · CitlaliKeys.exe](https://github.com/5548-o/CitlaliKeys/releases/latest/download/CitlaliKeys.exe)**　[查看版本和校验值](https://github.com/5548-o/CitlaliKeys/releases/latest)

键鼠桌宠 · Windows 桌面伙伴，跟随光标、同步敲键与鼠标动作，支持五套角色和自定义 PNG。

## 开始使用

1. 在 Windows 10 或 11 上下载并双击 `CitlaliKeys.exe`。无需解压、安装或单独下载角色包。运行需要 .NET Framework 4.x。
2. 打开角色库，点击头像切换茜特菈莉、知更鸟、知更鸟·晴歌、桑多涅或奥黛塔。也可以将透明 PNG 拖入面板。
3. 关闭面板后桌宠会继续运行。右键系统托盘里的头像可以重新打开面板或退出。

单文件版首次启动会将随附资源释放到 `%LOCALAPPDATA%\CitlaliKeys`。设置和导入的角色也保存在这个目录下。

**共享屏幕时请留意**，桌宠和面板会显示按下的键。输入密码等敏感内容前，请先暂停同步。

更多帮助见[使用说明](使用说明.txt)和[角色包接口](角色接口说明.md)。

## 从源码构建

在 Windows 上使用 PowerShell，进入仓库根目录后运行以下命令。构建脚本使用系统的 64 位 .NET Framework 编译器。

```powershell
.\build.ps1 -SingleFile
.\test.ps1
```

第一条命令生成包含五套角色的 `CitlaliKeys.exe`，第二条命令运行角色渲染测试。
