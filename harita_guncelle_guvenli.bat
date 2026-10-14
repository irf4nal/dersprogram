@echo off
chcp 65001 > nul
color 0b

set "GEMINI_API_KEY=AQ.Ab8RN6IiyR1_g-Q8ujAaQbBOHw6bBpC4YDQzaWeMXd81seZlwQ"
set "GOOGLE_API_KEY=AQ.Ab8RN6IiyR1_g-Q8ujAaQbBOHw6bBpC4YDQzaWeMXd81seZlwQ"

echo ===================================================
echo Graphify Otomatik Harita Guncelleme Araci
echo ===================================================
echo.

echo [1/3] .gitignore dosyasi ayarlaniyor...
:: Eger dosya yoksa olustur
if not exist .gitignore type nul > .gitignore

:: obj/ ve bin/ kelimelerini ara, yoksa ekle (Guvende olmak icin)
findstr /x /c:"obj/" .gitignore >nul || echo obj/>> .gitignore
findstr /x /c:"bin/" .gitignore >nul || echo bin/>> .gitignore

echo Gereksiz derleme (obj ve bin) dosyalari haritadan cikarildi (Mevcut kurallar korundu).
echo.

echo [2/3] Kod haritasi cikariliyor (Lutfen bekleyin)...
call uvx --from "graphifyy[gemini]" graphify .
echo.

echo [3/3] Harita raporlaniyor ve kumeleme (Cluster) yapiliyor...
call uvx --from "graphifyy[gemini]" graphify cluster-only .
echo.

echo ===================================================
echo ISLEM TAMAMLANDI! 
echo ===================================================
if /i not "%1"=="--no-pause" pause
