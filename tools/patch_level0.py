import argparse
import os
import UnityPy


def main():
    parser = argparse.ArgumentParser(description="Patch level0 splash credits text and Yeti caravan position.")
    parser.add_argument("--game-dir", required=True, help="Path to 睦头大冒险_PC版 directory")
    args = parser.parse_args()

    level0_path = os.path.join(args.game_dir, "睦头大冒险_Data", "level0")
    env = UnityPy.load(level0_path)

    new_text = (
        "                                 游戏改版:XIAOMULINK & bobobuzibi\n"
        "                              音频改编:莉可Kurisu\n"
        "                               贴图素材:春也Haruya & LTC-Official & xe08\n"
        "                                PC移植与优化:Yukisomu\n"
        "                               (本游戏免费分享，仅供个人娱乐)"
    )

    patched_text = False
    patched_yeti = False

    for obj in env.objects:
        if obj.type.name == "TextMesh" and obj.path_id == 101:
            d = obj.read()
            d.m_Text = new_text
            d.m_LineSpacing = 0.92
            d.save()
            patched_text = True
        elif obj.type.name == "GameObject":
            gd = obj.read()
            if gd.m_Name == "Yeti":
                for comp in gd.m_Component:
                    c = comp.component
                    if c.type.name == "Transform":
                        td = c.read()
                        # Move bottom running animal caravan slightly down so it never blocks the 5 lines of credits
                        td.m_LocalPosition.y = -3.8
                        td.save()
                        patched_yeti = True

    assert patched_text, "TextMesh #101 not found!"
    assert patched_yeti, "Yeti Transform not found!"

    with open(level0_path, "wb") as f:
        f.write(env.file.save())

    # Read back to verify integrity
    env2 = UnityPy.load(level0_path)
    for obj in env2.objects:
        if obj.type.name == "TextMesh" and obj.path_id == 101:
            d2 = obj.read()
            print("Verified TextMesh #101 lineSpacing =", d2.m_LineSpacing)
            print(d2.m_Text)
        elif obj.type.name == "GameObject":
            gd2 = obj.read()
            if gd2.m_Name == "Yeti":
                for comp in gd2.m_Component:
                    c = comp.component
                    if c.type.name == "Transform":
                        print("Verified Yeti pos.y =", c.read().m_LocalPosition.y)


if __name__ == "__main__":
    main()
