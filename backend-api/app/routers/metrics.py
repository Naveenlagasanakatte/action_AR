import threading
from collections import defaultdict

from fastapi import APIRouter, Response

router = APIRouter(tags=["Observability"])

_lock = threading.Lock()
_http_requests_total: dict[tuple[str, str, int], int] = defaultdict(int)
_http_duration_sum_ms: dict[tuple[str, str], float] = defaultdict(float)
_http_duration_count: dict[tuple[str, str], int] = defaultdict(int)


def record_http_request(method: str, route_tpl: str, status_code: int, duration_ms: float) -> None:
    with _lock:
        _http_requests_total[(method, route_tpl, status_code)] += 1
        _http_duration_sum_ms[(method, route_tpl)] += duration_ms
        _http_duration_count[(method, route_tpl)] += 1


@router.get("/metrics", include_in_schema=False)
async def prometheus_metrics() -> Response:
    lines = [
        "# HELP lightwars_http_requests_total Total HTTP requests by method, route, and status.",
        "# TYPE lightwars_http_requests_total counter",
    ]
    with _lock:
        for (method, route_tpl, status), count in sorted(_http_requests_total.items()):
            lines.append(
                f'lightwars_http_requests_total{{method="{method}",'
                f'route="{route_tpl}",status="{status}"}} {count}'
            )
        lines.append(
            "# HELP lightwars_http_request_duration_ms_sum "
            "Sum of HTTP request durations in ms."
        )
        lines.append("# TYPE lightwars_http_request_duration_ms_sum counter")
        for (method, route_tpl), total_ms in sorted(_http_duration_sum_ms.items()):
            lines.append(
                f'lightwars_http_request_duration_ms_sum{{method="{method}",'
                f'route="{route_tpl}"}} {total_ms:.2f}'
            )
        lines.append("# HELP lightwars_http_request_duration_ms_count Count of HTTP requests.")
        lines.append("# TYPE lightwars_http_request_duration_ms_count counter")
        for (method, route_tpl), cnt in sorted(_http_duration_count.items()):
            lines.append(
                f'lightwars_http_request_duration_ms_count{{method="{method}",'
                f'route="{route_tpl}"}} {cnt}'
            )

    return Response(content="\n".join(lines) + "\n", media_type="text/plain; version=0.0.4")
