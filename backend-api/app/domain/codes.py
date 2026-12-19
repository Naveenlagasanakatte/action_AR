import re
import secrets

# 31-char unambiguous alphabet (no 0, O, 1, I, L)
CODE_ALPHABET = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"
CODE_LENGTH = 6
_CODE_RE = re.compile(rf"^[{CODE_ALPHABET}]{{{CODE_LENGTH}}}$")


def generate_room_code() -> str:
    return "".join(secrets.choice(CODE_ALPHABET) for _ in range(CODE_LENGTH))


def normalize_room_code(raw: str) -> str:
    cleaned = raw.strip().replace("-", "").replace(" ", "").upper()
    if not _CODE_RE.match(cleaned):
        raise ValueError("Invalid room code format")
    return cleaned
