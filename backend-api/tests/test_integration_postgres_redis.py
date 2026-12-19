"""Integration tests requiring live Postgres + Redis (CI services or testcontainers)."""
import os

import pytest


@pytest.mark.integration
def test_postgres_redis_integration_placeholder():
    if not os.getenv("RUN_INTEGRATION"):
        pytest.skip(
            "Set RUN_INTEGRATION=1 with Postgres & Redis running for DB/Lua tests."
        )
