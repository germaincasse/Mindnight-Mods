import sys, os, UnityPy

data = sys.argv[1]
for i in range(0, 40):
    p = os.path.join(data, f"level{i}")
    if not os.path.exists(p):
        continue
    env = UnityPy.load(p)
    scripts = set()
    gos = 0
    for obj in env.objects:
        if obj.type.name == "GameObject":
            gos += 1
        elif obj.type.name == "MonoBehaviour":
            try:
                mb = obj.read(check_read=False)
                s = mb.m_Script.read()
                scripts.add(s.m_ClassName)
            except Exception as e:
                pass
    keys = [k for k in ["PlayReference", "PlayManager", "MainMenuScreen", "SubsceneManager", "SplashScene", "LoadingManager", "OptionsScreen", "SettingsScreen", "ChatControl", "NodeDisplay"] if k in scripts]
    print(f"level{i}: GOs={gos} scripts={len(scripts)} keys={keys}")
