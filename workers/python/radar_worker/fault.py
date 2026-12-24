"""Whose fault a failed attempt was; the Python twin of `SourceFaultClassifier` in Radar.Sources.

It reads exception types, curl error codes and HTTP statuses, never messages, so what it returns is safe to store.
"""

from __future__ import annotations

from dataclasses import dataclass

from .contracts import ErrorCodes

OURS, SOURCE_DOWN, NETWORK, TLS, BLOCKED, CHANGED, UNKNOWN = "Ours", "SourceDown", "Network", "Tls", "Blocked", "Changed", "Unknown"
DNS, CONNECT, REQUEST, RESPONSE, PARSE = "Dns", "Connect", "Request", "Response", "Parse"

FAULT_KINDS = frozenset({OURS, SOURCE_DOWN, NETWORK, TLS, BLOCKED, CHANGED, UNKNOWN})
PHASES = frozenset({DNS, CONNECT, TLS, REQUEST, RESPONSE, PARSE})


@dataclass(frozen=True)
class Fault:
    kind: str
    phase: str | None = None
    exception_type: str | None = None


# libcurl error codes: https://curl.se/libcurl/c/libcurl-errors.html
_CURL = {
    6: Fault(NETWORK, DNS, "CurlError:COULDNT_RESOLVE_HOST"),
    5: Fault(NETWORK, DNS, "CurlError:COULDNT_RESOLVE_PROXY"),
    7: Fault(SOURCE_DOWN, CONNECT, "CurlError:COULDNT_CONNECT"),
    28: Fault(NETWORK, CONNECT, "CurlError:OPERATION_TIMEDOUT"),
    35: Fault(TLS, TLS, "CurlError:SSL_CONNECT_ERROR"),
    51: Fault(TLS, TLS, "CurlError:PEER_FAILED_VERIFICATION"),
    58: Fault(TLS, TLS, "CurlError:SSL_CERTPROBLEM"),
    60: Fault(TLS, TLS, "CurlError:SSL_CACERT"),
    52: Fault(SOURCE_DOWN, RESPONSE, "CurlError:GOT_NOTHING"),
    56: Fault(SOURCE_DOWN, REQUEST, "CurlError:RECV_ERROR"),
    55: Fault(SOURCE_DOWN, REQUEST, "CurlError:SEND_ERROR"),
}


def from_exception(error: BaseException | None) -> Fault | None:
    """Classifies an exception and its causes; None when none of them says anything about the network or the source."""
    seen = 0
    while error is not None and seen < 8:
        code = getattr(error, "code", None)
        if isinstance(code, int) and code in _CURL:
            return _CURL[code]
        if isinstance(error, TimeoutError):
            return Fault(NETWORK, CONNECT, "TimeoutError")
        error = error.__cause__ or error.__context__
        seen += 1
    return None


def from_http_status(status: int) -> Fault:
    if status in (401, 403, 429):
        kind = BLOCKED
    elif status == 408 or status >= 500:
        kind = SOURCE_DOWN
    elif status >= 400:
        kind = CHANGED
    else:
        kind = UNKNOWN
    return Fault(kind, RESPONSE, f"HttpStatus:{status}")


def for_error_code(code: str | None) -> Fault:
    """What an error code says by itself, for the scrapers that do not report a fault."""
    if code == ErrorCodes.PARSE_ERROR:
        return Fault(CHANGED, PARSE)
    if code in (ErrorCodes.ANTI_BOT_CHALLENGE, ErrorCodes.CAPTCHA_REQUIRED, ErrorCodes.CONSULTANT_IDENTITY_REQUIRED, ErrorCodes.RATE_LIMITED):
        return Fault(BLOCKED, RESPONSE)
    if code == ErrorCodes.TIMEOUT:
        return Fault(UNKNOWN, REQUEST)
    if code == ErrorCodes.SOURCE_UNAVAILABLE:
        return Fault(UNKNOWN)
    return Fault(OURS)
