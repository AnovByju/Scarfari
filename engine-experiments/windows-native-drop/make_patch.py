import os
from pathlib import Path
import difflib
root=Path(os.environ.get("SCARFARI_NATIVE_TEST_ROOT", str(Path(__file__).resolve().parents[2] / "TestResults")))
base=root/'webkit-native-mse-source'
eng=root/'webkit-native-build/engine-rel'
here=Path(__file__).resolve().parent
out=here.parents[1]/'TestResults/native-drop-experiment'
items=[
    (base/'Source/WebKit/UIProcess/win/WebView.cpp','Source/WebKit/UIProcess/win/WebView.cpp'),
    (base/'Source/WebCore/platform/win/DragDataWin.cpp','Source/WebCore/platform/win/DragDataWin.cpp'),
    (eng/'WebKit/DerivedSources/GeneratedSerializersShared.cpp','engine-rel/WebKit/DerivedSources/GeneratedSerializersShared.cpp')
]
patch=[]
for old,relative in items:
    a=old.read_text(encoding='utf-8').splitlines(True)
    b=(out/old.name).read_text(encoding='utf-8').splitlines(True)
    patch.extend(difflib.unified_diff(a,b,'a/'+relative,'b/'+relative))
(here/'engine.patch').write_text(''.join(patch),encoding='utf-8',newline='\n')

