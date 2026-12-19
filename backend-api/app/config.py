import os

from pydantic import BaseModel, Field

try:
    from pydantic_settings import BaseSettings, SettingsConfigDict
except ImportError:  # pragma: no cover
    BaseSettings = None  # type: ignore[assignment,misc]
    SettingsConfigDict = None  # type: ignore[assignment,misc]

DEFAULT_DEV_JWT = "dev-only-insecure-secret-key-at-least-32-bytes-long"


class _BaseCfg(BaseSettings if BaseSettings is not None else BaseModel):  # type: ignore[misc]
    if SettingsConfigDict is not None:
        model_config = SettingsConfigDict(
            env_file=".env",
            env_file_encoding="utf-8",
            extra="ignore",
        )

    app_env: str = Field(default_factory=lambda: os.getenv("APP_ENV", "development"))
    app_version: str = Field(default_factory=lambda: os.getenv("APP_VERSION", "0.1.0"))
    log_level: str = Field(default_factory=lambda: os.getenv("LOG_LEVEL", "INFO"))
    min_client_version: str = Field(default_factory=lambda: os.getenv(
        "MIN_CLIENT_VERSION",
        "0.1.0",
    ))
    public_base_url: str = Field(default_factory=lambda: os.getenv(
        "PUBLIC_BASE_URL",
        "https://lightwars.example.com",
    ))

    postgres_user: str = Field(default_factory=lambda: os.getenv("POSTGRES_USER", "lightwars"))
    postgres_password: str = Field(default_factory=lambda: os.getenv(
        "POSTGRES_PASSWORD",
        "lightwars_dev_only",
    ))
    postgres_db: str = Field(default_factory=lambda: os.getenv("POSTGRES_DB", "lightwars"))
    postgres_host: str = Field(default_factory=lambda: os.getenv("POSTGRES_HOST", "localhost"))
    postgres_port: int = Field(default_factory=lambda: int(os.getenv("POSTGRES_PORT", "5432")))
    db_pool_size: int = 10
    db_max_overflow: int = 10
    db_statement_timeout_ms: int = 5000

    redis_host: str = Field(default_factory=lambda: os.getenv("REDIS_HOST", "localhost"))
    redis_port: int = Field(default_factory=lambda: int(os.getenv("REDIS_PORT", "6379")))
    readiness_timeout_s: float = 1.5

    # Auth & JWT
    jwt_secret_keys: str = Field(default_factory=lambda: os.getenv(
        "JWT_SECRET_KEYS",
        DEFAULT_DEV_JWT,
    ))
    jwt_active_kid: str = Field(default_factory=lambda: os.getenv("JWT_ACTIVE_KID", "dev-k1"))
    jwt_issuer: str = "lightwars-api"
    jwt_audience: str = "lightwars-client"
    access_ttl_seconds: int = 900
    refresh_ttl_seconds: int = 30 * 86400
    refresh_grace_seconds: int = 10

    # EdDSA Match Ticket
    ticket_private_key_path: str = Field(default_factory=lambda: os.getenv(
        "TICKET_PRIVATE_KEY_PATH",
        "",
    ))
    ticket_public_key_path: str = Field(default_factory=lambda: os.getenv(
        "TICKET_PUBLIC_KEY_PATH",
        "",
    ))
    ticket_ttl_seconds: int = 300

    # Rooms & Match Server
    room_ttl_seconds: int = Field(default_factory=lambda: int(os.getenv(
        "ROOM_TTL_SECONDS",
        "1800",
    )))
    room_max_ttl_seconds: int = Field(default_factory=lambda: int(os.getenv(
        "ROOM_MAX_TTL_SECONDS",
        "14400",
    )))
    match_server_public_addrs: str = Field(default_factory=lambda: os.getenv(
        "MATCH_SERVER_PUBLIC_ADDRS",
        "127.0.0.1:7777:local",
    ))

    # Scoring & Solo Limits (placeholders for Phase 10)
    solo_daily_xp_cap: int = 1500
    solo_match_xp_cap: int = 250
    pvp_match_xp_cap: int = 500
    pvp_min_duration_s: int = 60

    # Rate Limiting & Security
    rate_limit_guest_per_min: int = 20
    rate_limit_guest_per_day: int = 100
    rate_limit_refresh_per_min: int = 30
    rate_limit_room_create_per_min: int = 10
    rate_limit_room_join_per_min: int = 20
    rate_limit_room_get_per_min: int = 60
    rate_limit_room_404_per_min: int = 10
    max_body_bytes: int = 16384
    request_timeout_s: float = 10.0

    service_keys: str = Field(default_factory=lambda: os.getenv(
        "SERVICE_KEYS",
        "match-server:dev-hmac-secret-change-in-prod",
    ))
    trusted_proxies: str = Field(default_factory=lambda: os.getenv(
        "TRUSTED_PROXIES",
        "127.0.0.1/32",
    ))
    internal_allowed_ips: str = Field(default_factory=lambda: os.getenv("INTERNAL_ALLOWED_IPS", ""))

    @property
    def is_production(self) -> bool:
        return self.app_env.lower() == "production"

    @property
    def postgres_dsn(self) -> str:
        return (
            f"postgresql://{self.postgres_user}:{self.postgres_password}"
            f"@{self.postgres_host}:{self.postgres_port}/{self.postgres_db}"
        )

    @property
    def async_postgres_dsn(self) -> str:
        return (
            f"postgresql+asyncpg://{self.postgres_user}:{self.postgres_password}"
            f"@{self.postgres_host}:{self.postgres_port}/{self.postgres_db}"
        )

    def parsed_jwt_keys(self) -> list[str]:
        return [k.strip() for k in self.jwt_secret_keys.split(",") if k.strip()]

    def parsed_service_keys(self) -> dict[str, str]:
        out: dict[str, str] = {}
        for item in self.service_keys.split(","):
            if ":" in item:
                sid, sec = item.split(":", 1)
                out[sid.strip()] = sec.strip()
        return out

    def validate_production_secrets(self) -> None:
        if not self.is_production:
            return
        keys = self.parsed_jwt_keys()
        if not keys or any(k == DEFAULT_DEV_JWT or len(k.encode("utf-8")) < 32 for k in keys):
            raise RuntimeError(
                "Refusing to start in production with default, empty, or <32-byte JWT secret."
            )


Settings = _BaseCfg


def get_settings() -> Settings:
    return Settings()
