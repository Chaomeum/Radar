"""Name similarity, same as Radar.Sources.Matching (NameNormalizer, NormalizedName and NameSimilarity), so the same name gets the same score in C# and in Python."""

from __future__ import annotations

import unicodedata

LEGAL_FORMS = {
    "SAC", "SAA", "SA", "SRL", "EIRL", "SCRL", "SAS", "SPA", "SL", "SLU", "SAU",
    "LTD", "LTDA", "LLC", "LLP", "LP", "PLC", "INC", "CORP", "CORPORATION", "CO", "COMPANY", "LIMITED",
    "GMBH", "AG", "BV", "NV", "CIA", "JSC", "PJSC", "OJSC", "CJSC", "OOO", "FZE", "FZCO", "FZC", "PTE", "PTY",
}

LEGAL_PHRASES = sorted(
    (
        phrase.split(" ")
        for phrase in (
            "SOCIEDAD COMERCIAL DE RESPONSABILIDAD LIMITADA",
            "EMPRESA INDIVIDUAL DE RESPONSABILIDAD LIMITADA",
            "SOCIEDAD DE RESPONSABILIDAD LIMITADA",
            "SOCIEDAD POR ACCIONES SIMPLIFICADA",
            "SOCIEDAD ANONIMA CERRADA",
            "SOCIEDAD ANONIMA ABIERTA",
            "SOCIEDAD ANONIMA",
            "SOCIEDAD CIVIL",
            "S DE RL DE CV",
            "SA DE CV",
            "S DE RL",
            "DE CV",
            "Y COMPANIA",
            "Y CIA",
            "AND CO",
            "CO LTD",
            "PTY LTD",
            "PTE LTD",
        )
    ),
    key=len,
    reverse=True,
)

STOP_WORDS = {"DE", "DEL", "LA", "LAS", "LOS", "EL", "Y", "E", "THE", "OF", "AND", "DA", "DO", "DOS", "DAS"}


def basic(text: str | None) -> str:
    """Uppercase, without accents or punctuation; dots are dropped so "S.A.C." becomes "SAC"."""
    if not text or not text.strip():
        return ""
    out: list[str] = []
    pending_space = False
    for char in unicodedata.normalize("NFD", text):
        if unicodedata.category(char) == "Mn" or char in ".'’`´":
            continue
        if char.isalnum():
            if pending_space and out:
                out.append(" ")
            pending_space = False
            out.append(char.upper())
        else:
            pending_space = True
    return "".join(out)


def tokens(text: str | None) -> list[str]:
    value = basic(text)
    return value.split(" ") if value else []


def _join_single_letters(parts: list[str]) -> list[str]:
    result: list[str] = []
    run = ""
    for part in parts:
        if len(part) == 1 and part.isalpha():
            run += part
        else:
            if run:
                result.append(run)
                run = ""
            result.append(part)
    if run:
        result.append(run)
    return result


def _strip_trailing_legal_forms(parts: list[str]) -> None:
    changed = True
    while changed and len(parts) > 1:
        changed = False
        for phrase in LEGAL_PHRASES:
            if len(parts) > len(phrase) and parts[len(parts) - len(phrase):] == phrase:
                del parts[len(parts) - len(phrase):]
                changed = True
                break
        if not changed and len(parts) > 1 and parts[-1] in LEGAL_FORMS:
            parts.pop()
            changed = True


def normalize(name: str | None, subject_type: str) -> str:
    """Normalized name to compare; for companies the trailing legal forms are removed."""
    parts = tokens(name)
    if subject_type == "Company" and len(parts) > 1:
        parts = _join_single_letters(parts)
        _strip_trailing_legal_forms(parts)
    return " ".join(parts)


class NormalizedName:
    def __init__(self, value: str) -> None:
        self.value = value or ""
        self.tokens = self.value.split(" ") if self.value else []
        self.sorted_value = " ".join(sorted(self.tokens))
        self.distinct_tokens = sorted(set(self.tokens))
        key = [token for token in self.distinct_tokens if token not in STOP_WORDS]
        self.key_tokens = key if key else self.distinct_tokens

    @staticmethod
    def of(name: str | None, subject_type: str) -> "NormalizedName":
        return NormalizedName(normalize(name, subject_type))


def _lcs(a: str, b: str) -> int:
    if len(b) > len(a):
        a, b = b, a
    previous = [0] * (len(b) + 1)
    for char_a in a:
        current = [0]
        for j, char_b in enumerate(b, start=1):
            current.append(previous[j - 1] + 1 if char_a == char_b else max(previous[j], current[j - 1]))
        previous = current
    return previous[len(b)]


def ratio(a: str, b: str) -> float:
    if not a and not b:
        return 100.0
    if not a or not b:
        return 0.0
    return 200.0 * _lcs(a, b) / (len(a) + len(b))


def _combine(sect: str, rest: list[str]) -> str:
    tail = " ".join(rest)
    if not sect:
        return tail
    return sect if not tail else sect + " " + tail


def _token_set_ratio(a: NormalizedName, b: NormalizedName) -> tuple[float, int]:
    shared = [token for token in a.distinct_tokens if token in b.distinct_tokens]
    only_a = [token for token in a.distinct_tokens if token not in b.distinct_tokens]
    only_b = [token for token in b.distinct_tokens if token not in a.distinct_tokens]
    shared_key = sum(1 for token in shared if token not in STOP_WORDS)
    if shared and (not only_a or not only_b):
        return 100.0, shared_key
    sect = " ".join(shared)
    combined_a, combined_b = _combine(sect, only_a), _combine(sect, only_b)
    best = ratio(combined_a, combined_b)
    if sect:
        best = max(best, ratio(sect, combined_a), ratio(sect, combined_b))
    return best, shared_key


def _round_half_even(value: float) -> float:
    return round(value, 1)


def score(a: NormalizedName, b: NormalizedName) -> float:
    """The score used to decide a match (0 to 100)."""
    if not a.value or not b.value:
        return 0.0
    if a.value == b.value or a.sorted_value == b.sorted_value:
        return 100.0
    sort = ratio(a.sorted_value, b.sorted_value)
    token_set, shared_key = _token_set_ratio(a, b)
    if shared_key < 2:
        return _round_half_even(sort)
    coverage = shared_key / max(len(a.key_tokens), len(b.key_tokens))
    return _round_half_even(max(sort, token_set * (0.7 + 0.3 * min(1.0, coverage))))


def may_match(a: NormalizedName, b: NormalizedName) -> bool:
    """Cheap prefilter: some pair of key words shares its first three letters (or is equal, if short)."""
    for x in a.key_tokens:
        for y in b.key_tokens:
            if (x == y) if (len(x) < 3 or len(y) < 3) else (x[:3] == y[:3]):
                return True
    return False
