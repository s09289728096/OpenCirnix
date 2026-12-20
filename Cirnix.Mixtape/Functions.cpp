#include "Warcraft.h"

//void HideDll(HMODULE hModule)
//{
//	DWORD dwPEB_LDR_DATA = NULL;
//
//	_asm
//	{
//		pushad;
//		pushfd;
//		mov eax, fs:[30h]
//		mov eax, [eax+0Ch]
//		mov dwPEB_LDR_DATA, eax
//
//		//InLoadOrderModuleList:
//			mov esi, [eax+0Ch]
//			mov edx, [eax+10h]
//
//		LoopInLoadOrderModuleList:
//			lodsd
//			mov esi, eax
//			mov ecx, [eax+18h]
//			cmp ecx, hModule
//			jne SkipA
//			mov ebx, [eax]
//			mov ecx, [eax+4]
//			mov [ecx], ebx
//			mov [ebx+4], ecx
//			jmp InMemoryOrderModuleList
//
//		SkipA:
//			cmp edx, esi
//			jne LoopInLoadOrderModuleList
//
//		InMemoryOrderModuleList:
//			mov eax, dwPEB_LDR_DATA
//			mov esi, [eax+14h]
//			mov edx, [eax+18h]
//
//		LoopInMemoryOrderModuleList:
//			lodsd
//			mov esi, eax
//			mov ecx, [eax+10h]
//			cmp ecx, hModule
//			jne SkipB
//			mov ebx, [eax]
//			mov ecx, [eax+4]
//			mov [ecx], ebx
//			mov [ebx+4], ecx
//			jmp InInitializationOrderModuleList
//
//		SkipB:
//			cmp edx, esi
//			jne LoopInMemoryOrderModuleList
//
//		InInitializationOrderModuleList:
//			mov eax, dwPEB_LDR_DATA
//			mov esi, [eax+1Ch]
//			mov edx, [eax+20h]
//
//		LoopInInitializationOrderModuleList:
//			lodsd
//			mov esi, eax
//			mov ecx, [eax+08h]
//			cmp ecx, hModule
//			jne SkipC
//			mov ebx, [eax]
//			mov ecx, [eax+4]
//			mov [ecx], ebx
//			mov [ebx+4], ecx
//			jmp Finished
//
//		SkipC:
//			cmp edx, esi
//			jne LoopInInitializationOrderModuleList
//
//		Finished:
//			popfd;
//			popad;
//	}
//}

void Patch(DWORD dwBaseAddress, const char *szData, int iSize)
{
	if (dwBaseAddress == 0 || szData == NULL || iSize <= 0)
		return;

	DWORD dwOldProtection = 0;
	if (!VirtualProtect((LPVOID)dwBaseAddress, static_cast<SIZE_T>(iSize), PAGE_EXECUTE_READWRITE, &dwOldProtection))
		return;

	CopyMemory((LPVOID)dwBaseAddress, szData, static_cast<SIZE_T>(iSize));

	DWORD dwRestoreProtection = 0;
	VirtualProtect((LPVOID)dwBaseAddress, static_cast<SIZE_T>(iSize), dwOldProtection, &dwRestoreProtection);
	FlushInstructionCache(GetCurrentProcess(), (LPCVOID)dwBaseAddress, static_cast<SIZE_T>(iSize));
}

//std::vector<waroffsetdata> offsetslist;
//
//int __stdcall AddNewOffset_(int address, int data, unsigned int FeatureFlag)
//{
//	for (unsigned int i = 0; i < offsetslist.size(); i++)
//	{
//		if (offsetslist[i].offaddr == address)
//		{
//			return 0;
//		}
//	}
//
//	waroffsetdata temp;
//	temp.offaddr = address;
//	temp.offdata = data;
//	temp.newdataapp = false;
//	temp.FeatureFlag = FeatureFlag;
//	offsetslist.push_back(temp);
//
//	return 1;
//}
//
//int __stdcall UpdateNewDataOffest(int address)
//{
//	for (auto & offdata : offsetslist)
//	{
//		if (offdata.offaddr == address)
//		{
//			offdata.newdataapp = true;
//			offdata.offnewdata = *(int*)address;
//			return 1;
//		}
//	}
//	return 0;
//}
//
//
//BOOL PlantDetourJMP(BYTE* source, const BYTE* destination, size_t length)
//{
//	DWORD oldProtection;
//	BOOL bRet = VirtualProtect(source, length, PAGE_EXECUTE_READWRITE, &oldProtection);
//
//	if (bRet == FALSE)
//		return FALSE;
//
//	source[0] = 0xE9;
//	*(DWORD*)(source + 1) = (DWORD)(destination - source) - 5;
//
//	for (unsigned int i = 5; i < length; i++)
//		source[i] = 0x90;
//
//	VirtualProtect(source, length, oldProtection, &oldProtection);
//	FlushInstructionCache(GetCurrentProcess(), source, length);
//	return TRUE;
//}

static bool Utf8ToWide(const char *src, wchar_t *dst, size_t dstCap)
{
	if (src == NULL || dst == NULL || dstCap == 0)
		return false;

	int written = MultiByteToWideChar(CP_UTF8, 0, src, -1, dst, static_cast<int>(dstCap));
	if (written <= 0)
	{
		dst[0] = L'\0';
		return false;
	}

	return true;
}

void ResolveIniPath(HMODULE hModule)
{
	const wchar_t *kFallback = L".\\Cirnix.ini";
	const wchar_t *kIniName = L"Cirnix.ini";
	wcscpy_s(g_IniPathW, _countof(g_IniPathW), kFallback);

	if (hModule == NULL)
		return;

	wchar_t modulePath[MAX_PATH] = {};
	DWORD len = GetModuleFileNameW(hModule, modulePath, _countof(modulePath));
	if (len == 0 || len >= _countof(modulePath))
		return;

	wchar_t *lastSlash = wcsrchr(modulePath, L'\\');
	wchar_t *lastFwdSlash = wcsrchr(modulePath, L'/');
	if (lastFwdSlash != NULL && (lastSlash == NULL || lastFwdSlash > lastSlash))
		lastSlash = lastFwdSlash;

	if (lastSlash == NULL)
		return;

	const size_t dirLen = static_cast<size_t>((lastSlash - modulePath) + 1);
	const size_t iniNameLen = wcslen(kIniName);
	if (dirLen + iniNameLen + 1 > _countof(g_IniPathW))
		return;

	wmemcpy(g_IniPathW, modulePath, dirLen);
	wmemcpy(g_IniPathW + dirLen, kIniName, iniNameLen + 1);
}

void SettingInitialize()
{
	if (FileExists(g_IniPathW))
		return;

	SettingSet("Mana Bar", "0");
	SettingSet("Show AS & MS in Number", "0");
	//SettingSet("Show HP & MP Regen", "0");
}

void SettingSet(const char *szKey, const char *szValue)
{
	wchar_t wKey[128] = {};
	wchar_t wValue[256] = {};
	if (!Utf8ToWide(szKey, wKey, _countof(wKey)) || !Utf8ToWide(szValue, wValue, _countof(wValue)))
		return;

	WritePrivateProfileStringW(L"Cirnix", wKey, wValue, g_IniPathW);
}

bool SettingGet(const char *szKey)
{
	wchar_t wKey[128] = {};
	if (!Utf8ToWide(szKey, wKey, _countof(wKey)))
		return false;

	return GetPrivateProfileIntW(L"Cirnix", wKey, 0, g_IniPathW) == 1;
}

void SettingGetLanguage(char *outLang, size_t outCap)
{
	if (outLang == NULL || outCap == 0)
		return;

	const char *kDefault = "zh-TW";
	if (outCap < 6)
	{
		outLang[0] = '\0';
		return;
	}

	wchar_t wLang[64] = {};
	GetPrivateProfileStringW(L"Cirnix", L"Language", L"zh-TW", wLang, _countof(wLang), g_IniPathW);

	wchar_t *start = wLang;
	while (*start == L' ' || *start == L'\t')
		++start;
	size_t len = wcslen(start);
	while (len > 0 && (start[len - 1] == L' ' || start[len - 1] == L'\t'))
	{
		start[len - 1] = L'\0';
		--len;
	}

	const char *canonical = kDefault;
	if (_wcsicmp(start, L"zh-CN") == 0)
		canonical = "zh-CN";
	else if (_wcsicmp(start, L"ko-KR") == 0)
		canonical = "ko-KR";

	strcpy_s(outLang, outCap, canonical);
}

bool FileExists(const wchar_t *szFile)
{
	if (szFile == NULL || szFile[0] == L'\0')
		return false;

	DWORD attrs = GetFileAttributesW(szFile);
	return attrs != INVALID_FILE_ATTRIBUTES && (attrs & FILE_ATTRIBUTE_DIRECTORY) == 0;
}