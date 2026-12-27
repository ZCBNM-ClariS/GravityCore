# GravityCore Browser Bridge (可选扩展)

GravityCore (引力核) v1.1.9 默认采用**零配置原生监测**（下载目录 `.crdownload`、窗口标题 `(N)` 未读数、Windows 通知库与 Favicon 缓存），无需安装此扩展即可使用下载进度环和通知角标。

如需获得 **100% 精确的下载进度百分比与实时网页通知/Favicon**，可在 Chrome / Edge / Brave 中加载此可选扩展：

1. 打开 `chrome://extensions` 或 `edge://extensions`
2. 开启右上角「开发者模式」
3. 点击「加载已解压的扩展程序」，选择本目录 `browser_extension`

该扩展仅向本机回环地址 `http://127.0.0.1:47892/state` 推送状态，不向任何外部服务器发送数据。

开发者：ClariS
