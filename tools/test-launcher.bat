@echo off
rem Lance le launcher de dist/ avec les mods de dist/ (rien ne vient du site, rien n est publie).
set "MINDNIGHT_MODS_FEED=%~dp0..\dist"
for %%f in ("%~dp0..\dist\PlimpMods-*.exe") do start "" "%%f"
