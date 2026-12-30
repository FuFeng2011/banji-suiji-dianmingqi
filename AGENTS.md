# 班级随机点名器 · 项目约定

- 固定使用 C#、.NET Framework 4.8、WPF + HandyControl，不引入需要额外运行时的框架。
- 程序必须离线运行，不收集、上传或记录个人信息，不含遥测、自动更新、广告和第三方跳转。
- 源码构建入口：`powershell -NoProfile -File .\build.ps1`。
- 安装器构建入口：`powershell -NoProfile -File .\tools\build-installer.ps1`。
- 授权：MITNC-1.0（MIT + No Claude），分发时请保留 LICENSE 与版权声明。