import re
import unicodedata
from typing import Protocol, Set

_ALLOWED_RE = re.compile(r"^[A-Za-z0-9 _-]+$")
_FORBIDDEN_CHARS = re.compile(r"[\u200B-\u200D\uFEFF\u202A-\u202E\u2066-\u2069]")


class IContentFilter(Protocol):
    def is_allowed(self, text: str) -> bool: ...


class DenylistContentFilter:
    """Small baseline denylist filter (not exhaustive; expandable via config/moderator)."""

    def __init__(self, blocked: Set[str] | None = None) -> None:
        self._blocked = {w.lower() for w in (blocked or {"admin", "moderator", "system"})}

    def is_allowed(self, text: str) -> bool:
        low = text.lower()
        return not any(word in low for word in self._blocked)


def validate_display_name(raw: str, content_filter: IContentFilter | None = None) -> str:
    if _FORBIDDEN_CHARS.search(raw):
        raise ValueError("Display name contains forbidden zero-width or bidi characters")
    for ch in raw:
        if unicodedata.category(ch).startswith("C"):
            raise ValueError("Display name contains control characters")

    normalized = unicodedata.normalize("NFKC", raw).strip()
    collapsed = re.sub(r"\s+", " ", normalized)
    if len(collapsed) < 3 or len(collapsed) > 24:
        raise ValueError("Display name must be 3-24 characters")
    if not _ALLOWED_RE.match(collapsed):
        raise ValueError("Display name may only contain letters, digits, spaces, '_' and '-'")
    if content_filter is not None and not content_filter.is_allowed(collapsed):
        raise ValueError("Display name is not permitted")
    return collapsed
