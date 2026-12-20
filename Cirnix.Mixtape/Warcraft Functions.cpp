#include "Warcraft.h"
#pragma comment (lib, "Version.lib")

//DWORD GAME_GlobalClass = dwGameDll + 0xD326F0;		// AB4F80 D326F0
//DWORD GAME_PrintToScreen = dwGameDll + 0x3A8EB0;	// 2F8E40
//
//void TextPrint(char *szText, float fDuration)
//{
//	DWORD dwDuration = *((DWORD *)&fDuration);
//
//	__asm
//	{
//		PUSH	0xFFFFFFFF
//		PUSH	dwDuration
//		PUSH	szText
//		PUSH	0x0
//		PUSH	0x0
//		MOV		ECX, [GAME_GlobalClass]
//		MOV		ECX, [ECX]
//		CALL	GAME_PrintToScreen
//	}
//}
//
//void TextPrintEx(char *szText, ...)
//{
//	char szTextEx[8192] = {NULL};
//
//	va_list Args;
//	va_start(Args, szText);
//	vsprintf_s(szTextEx, szText, Args);
//	va_end(Args);
//
//	TextPrint(szTextEx);
//}

DWORD WarcraftVersion()
{
	const wchar_t *targetPath = L"Game.dll";
	wchar_t modulePath[MAX_PATH] = {};
	HMODULE hGameDll = GetModuleHandleW(L"Game.dll");
	if (hGameDll != NULL)
	{
		DWORD pathLen = GetModuleFileNameW(hGameDll, modulePath, _countof(modulePath));
		if (pathLen > 0 && pathLen < _countof(modulePath))
			targetPath = modulePath;
	}

	DWORD dwHandle = 0;
	DWORD dwLen    = GetFileVersionInfoSizeW(targetPath, &dwHandle);
	if (dwLen == 0)
		return 0;

	std::vector<BYTE> data(dwLen);
	if (!GetFileVersionInfoW(targetPath, dwHandle, dwLen, data.data()))
		return 0;

	LPVOID lpBuffer = NULL;
	UINT   uLen     = 0;
	if (!VerQueryValueW(data.data(), L"\\", &lpBuffer, &uLen) || lpBuffer == NULL || uLen < sizeof(VS_FIXEDFILEINFO))
		return 0;

	const VS_FIXEDFILEINFO *Version = static_cast<const VS_FIXEDFILEINFO *>(lpBuffer);
	return LOWORD(Version->dwFileVersionLS);
}