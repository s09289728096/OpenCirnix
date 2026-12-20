#include "Warcraft.h"

HMODULE g_hModule = NULL;
wchar_t g_IniPathW[MAX_PATH] = L".\\Cirnix.ini";

BOOL WINAPI DllMain(HMODULE hModule, DWORD dwReason, LPVOID lpReserved)
{
	if (dwReason == DLL_PROCESS_ATTACH)
	{
		g_hModule = hModule;
		DisableThreadLibraryCalls(hModule);
		ResolveIniPath(hModule);
		//HideDll((HMODULE)dwGameDll);
		//HideDll(hModule);
		if (WarcraftVersion() == 7680)
		{
			SettingInitialize();
			DreamUiInit();
			ManaBarInit();
		}
	}

	return TRUE;
}