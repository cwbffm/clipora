#!/bin/sh
cd "$(dirname "$0")"
mcs -sdk:4.5 -target:winexe -platform:anycpu -optimize+ -win32icon:app.ico -out:Clipora.exe \
  -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.Core.dll -r:System.Security.dll -r:System.Xml.dll \
  -resource:emoji_atlas.png,emoji_atlas.png -resource:emoji_pt.tsv,emoji_pt.tsv src/*.cs
