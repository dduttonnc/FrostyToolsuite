# version.dll startup shim

A tiny version.dll placed in the Veilguard folder. The game imports version.dll at
startup, so this loads before any game code. It forwards the real version APIs to
`%WinDir%\System32\version.dll` and pulls in CryptBase.dll (the signature bypass) as a
load-time dependency, so the bypass is active before the game validates mod data.

Built with mingw-w64: `sh build.sh`. CryptBase.dll must sit beside it in the game folder
(Frosty copies it there).
