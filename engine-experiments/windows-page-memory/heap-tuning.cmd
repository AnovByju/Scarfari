@echo off
rem Call this from the optimized launcher, before Scarfari.exe starts.
if "%SCARFARI_PAGE_MEMORY_DISABLE%"=="1" exit /b 0
set "JSC_smallHeapGrowthFactor=1.5"
set "JSC_mediumHeapGrowthFactor=1.3"
set "JSC_largeHeapGrowthFactor=1.15"
set "JSC_heapGrowthMaxIncrease=0.8"
exit /b 0