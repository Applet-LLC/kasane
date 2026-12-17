// 天狼（sirius）: MIT License, Copyright (C) 2008-2010, MATSUMOTO Reiji
#pragma once

#include <Msctf.h>
#include <sirius/commonValues.h>

extern HMODULE siriusHookModule;

// 共有メモリ。まだ開いていなければ NULL（開こうとはしない）。
CcommonValues* siriusValuesIfOpen();
