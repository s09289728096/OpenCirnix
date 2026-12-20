#pragma once
#include "Functions.h"

//struct waroffsetdata
//{
//	int offaddr;
//	int offdata;
//	bool newdataapp;
//	int offnewdata;
//	unsigned int FeatureFlag;
//};

//void HideDll(HMODULE hModule);

void Patch(DWORD dwBaseAddress, const char *szData, int iSize);
//int __stdcall AddNewOffset_(int address, int data, unsigned int FeatureFlag = 0);
//int __stdcall UpdateNewDataOffest(int address);
//BOOL PlantDetourJMP(BYTE* source, const BYTE* destination, size_t length);

void ResolveIniPath(HMODULE hModule);
void SettingInitialize();
void SettingSet(const char *szKey, const char *szValue);
bool SettingGet(const char *szKey);
void SettingGetLanguage(char *outLang, size_t outCap);
bool FileExists(const wchar_t *szFile);