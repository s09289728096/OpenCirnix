#include "Warcraft.h"
#pragma execution_character_set("utf-8")

typedef int (__stdcall *Storm503Fn)(int dest, const char *src, unsigned int maxLen);

DWORD Storm503 = dwGameDll + 0xA5FF4; // A5FF4	// 6EB5BE
DWORD Storm578 = dwGameDll + 0xA5F94; // A5F94	// 6EB5A6

static const char *MsFormat = "%0.0f";

static const char *const kHeroFmtZhTW = "%.1f/秒 (攻擊間隔: %.2f 秒)|n攻擊速度加成: %.0f%%|n最大攻速: %.1f/秒 (攻擊間隔: %.2f 秒)|n";
static const char *const kUnitFmtZhTW = "%.3f/秒 (攻擊間隔: %.2f 秒)|n攻擊速度加成: %.0f%%";

static const char *const kHeroFmtZhCN = "%.1f/秒 (攻击间隔: %.2f 秒)|n攻击速度加成: %.0f%%|n最大攻速: %.1f/秒 (攻击间隔: %.2f 秒)|n";
static const char *const kUnitFmtZhCN = "%.3f/秒 (攻击间隔: %.2f 秒)|n攻击速度加成: %.0f%%";

static const char *const kHeroFmtKoKR = "%.1f/초 (주기: %.2f 초)|n공격 속도 보너스: %.0f%%|n한계 속도: %.1f/초 (주기: %.2f 초)|n";
static const char *const kUnitFmtKoKR = "%.3f/초 (주기: %.2f 초)|n공격 속도 보너스: %.0f%%";

static const char *g_HeroFmt = kHeroFmtZhTW;
static const char *g_UnitFmt = kUnitFmtZhTW;


BOOL PlantDetourJMP(BYTE *source, const BYTE *destination, size_t length)
{
	if (source == NULL || destination == NULL || length < 5)
		return FALSE;

	DWORD oldProtection = 0;
	BOOL bRet = VirtualProtect(source, length, PAGE_EXECUTE_READWRITE, &oldProtection);

	if (bRet == FALSE)
		return FALSE;

	source[0] = 0xE9;
	*(DWORD *)(source + 1) = static_cast<DWORD>(
		reinterpret_cast<uintptr_t>(destination) - reinterpret_cast<uintptr_t>(source) - 5);

	for (size_t i = 5; i < length; i++)
		source[i] = 0x90;

	DWORD restoreProtection = 0;
	VirtualProtect(source, length, oldProtection, &restoreProtection);
	FlushInstructionCache(GetCurrentProcess(), source, length);
	return TRUE;
}


BOOL __stdcall IsHero(int unitaddr)
{
	if (unitaddr != 0)
	{
		uintptr_t addr = static_cast<uintptr_t>(static_cast<unsigned int>(unitaddr));
		unsigned int ishero = *(const unsigned int *)(addr + 48);
		ishero = ishero >> 24;
		ishero = ishero - 64;
		return ishero < 0x19;
	}
	return FALSE;
}

int __stdcall PrintAttackSpeedAndOtherInfo(int addr, float *attackspeed, float *BAT, int *unitaddr)
{
	if (addr != 0 && attackspeed != NULL && BAT != NULL && unitaddr != NULL && dwGameDll != 0)
	{
		float realBAT = *BAT;
		float fixedattackspeed = *attackspeed;
		float realattackspeed = fixedattackspeed;
		float maxattackspeed = *(const float *)(dwGameDll + 0xD33DA4);

		if (!std::isfinite(realBAT) || realBAT < 0.0f)
			realBAT = 0.0f;
		if (!std::isfinite(maxattackspeed) || maxattackspeed < 0.0f)
			maxattackspeed = 0.0f;

		bool realAsFinite = std::isfinite(realattackspeed);
		if (!realAsFinite)
			realattackspeed = 0.0f;
		if (!std::isfinite(fixedattackspeed))
			fixedattackspeed = 0.0f;

		if (maxattackspeed > 0.0f && fixedattackspeed > maxattackspeed)
			fixedattackspeed = maxattackspeed;

		if (realattackspeed < 0.0f)
			realattackspeed = 0.01f;
		if (fixedattackspeed < 0.0f)
			fixedattackspeed = 0.01f;

		float AttacksPerSec = 0.0f;
		float AttackReload = 0.0f;

		if (fixedattackspeed > 0.0f && realBAT > 0.0f)
		{
			float aps = fixedattackspeed / realBAT;
			if (std::isfinite(aps) && aps > 0.0f)
			{
				AttacksPerSec = aps;
				float reload = 1.0f / aps;
				if (std::isfinite(reload) && reload > 0.0f)
					AttackReload = reload;
			}
		}

		float AttackSpeedBonus = 0.0f;
		if (realAsFinite)
		{
			float rawBonus = realattackspeed * 100.0f - 100.0f;
			if (std::isfinite(rawBonus))
				AttackSpeedBonus = rawBonus;
		}

		char localBuf[512];
		localBuf[0] = '\0';
		int written = -1;

		if (/*IsNotBadUnit(*unitaddr) && */IsHero(*unitaddr))
		{
			float MaxAttacksPerSec = 0.0f;
			float MaxAttackReload = 0.0f;

			if (maxattackspeed > 0.0f && realBAT > 0.0f)
			{
				float maxAps = maxattackspeed / realBAT;
				if (std::isfinite(maxAps) && maxAps > 0.0f)
				{
					MaxAttacksPerSec = maxAps;
					float maxReload = 1.0f / maxAps;
					if (std::isfinite(maxReload) && maxReload > 0.0f)
						MaxAttackReload = maxReload;
				}
			}

			written = sprintf_s(localBuf, sizeof(localBuf), g_HeroFmt, AttacksPerSec, AttackReload, AttackSpeedBonus, MaxAttacksPerSec, MaxAttackReload);
		}
		else
		{
			written = sprintf_s(localBuf, sizeof(localBuf), g_UnitFmt, AttacksPerSec, AttackReload, AttackSpeedBonus);
		}

		if (written >= 0)
			((Storm503Fn)Storm503)(addr, localBuf, 0x200);
	}

	return 0;
}

void __declspec(naked) PrintAttackSpeedAndOtherInfoHook128f()
{
	__asm
	{
		push eax;
		mov eax, [esp + 0x14];
		test eax, eax;
		je JUSTEND;
		add eax, 0x30;
		push eax;
		add eax, 0x128;
		push eax;
		add eax, 0x58;
		push eax;
		push ecx;
		call PrintAttackSpeedAndOtherInfo;
	JUSTEND:
		pop eax;
		ret 8;
	}
}

void __declspec(naked) MsToInt()
{
	_asm
	{
		MOV	 [EBP-8], EAX
		MOV  EAX, DWORD PTR DS:[ESP]
		MOV  [EBP-0xC], EAX
		MOV  EAX, [EBP-8]

		FLD  DWORD PTR SS:[ESP+0x78]
		SUB  ESP, 8
		FSTP QWORD PTR SS:[ESP]
		PUSH MsFormat
		PUSH 7
		PUSH EAX
		CALL Storm578

		ADD  ESP, 0x18

		CALL Storm503
		PUSH [EBP-0xC]

		RETN
	}
}

void DreamUiInit()
{
	if (dwGameDll == 0)
		return;

	char lang[32] = {};
	SettingGetLanguage(lang, sizeof(lang));
	if (_stricmp(lang, "zh-CN") == 0)
	{
		g_HeroFmt = kHeroFmtZhCN;
		g_UnitFmt = kUnitFmtZhCN;
	}
	else if (_stricmp(lang, "ko-KR") == 0)
	{
		g_HeroFmt = kHeroFmtKoKR;
		g_UnitFmt = kUnitFmtKoKR;
	}
	else
	{
		g_HeroFmt = kHeroFmtZhTW;
		g_UnitFmt = kUnitFmtZhTW;
	}

	// Show AS & MS in Number
	if (SettingGet("Show AS & MS in Number"))
	{
		DWORD dwOldProtection = 0;
		LPVOID patchPage = (LPVOID)(dwGameDll + 0x3DEE20);
		const SIZE_T patchPageSize = 100;
		if (VirtualProtect(patchPage, patchPageSize, PAGE_EXECUTE_READWRITE, &dwOldProtection))
		{
			*(DWORD *)(dwGameDll + 0x3DEE2B) = static_cast<DWORD>(
				reinterpret_cast<uintptr_t>(MsToInt) - static_cast<uintptr_t>(dwGameDll + 0x3DEE2F));

			DWORD dwRestoreProtection = 0;
			VirtualProtect(patchPage, patchPageSize, dwOldProtection, &dwRestoreProtection);
			FlushInstructionCache(GetCurrentProcess(), patchPage, patchPageSize);
		}
		PlantDetourJMP((BYTE *)(dwGameDll + 0x3DDF60), (BYTE *)PrintAttackSpeedAndOtherInfoHook128f, 5);
	}
}
