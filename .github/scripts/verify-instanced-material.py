"""Verify the Resources material that keeps the vehicle and pedestrian shader variant."""

from pathlib import Path
import re
import sys


MATERIAL = Path("Assets/Resources/XCityVertexColorInstanced.mat")


def main():
    if not MATERIAL.is_file():
        print(f"Missing {MATERIAL}", file=sys.stderr)
        return 1

    source = MATERIAL.read_text(encoding="utf-8-sig")
    required_fields = {
        "XCityVertexColor shader GUID": (
            r"^  m_Shader: \{fileID: 4800000, guid: e9ec873b602d82341821e07870edc6f7, type: 3\}[ \t]*$"
        ),
        "GPU instancing enabled": r"^  m_EnableInstancingVariants: 1[ \t]*$",
        "empty legacy keywords": r"^  m_ShaderKeywords:[ \t]*$",
        "empty valid keyword list": r"^  m_ValidKeywords: \[\][ \t]*$",
        "empty invalid keyword list": r"^  m_InvalidKeywords: \[\][ \t]*$",
    }
    errors = [label for label, pattern in required_fields.items() if not re.search(pattern, source, re.MULTILINE)]
    if errors:
        print(f"{MATERIAL} must have: {', '.join(errors)}", file=sys.stderr)
        return 1

    print(f"Verified keyword-free GPU instancing in {MATERIAL}.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
