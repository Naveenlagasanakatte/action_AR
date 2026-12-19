import os

from pydantic import BaseModel, Field

try:
    from pydantic_settings import BaseSettings, SettingsConfigDict
except ImportError:  # pragma: no cover - fallback when pydantic-settings is not installed locally
    BaseSettings = None  # type: ignore[assignment,misc]
    SettingsConfigDict = None  # type: ignore[assignment,misc]


if BaseSettings is not None:

    class Settings(BaseSettings):
        model_config = SettingsConfigDict(env_file=".env", env_file_encoding="utf-8", extra="ignore")

        app_env: str = "development"
        app_version: str = "0.1.0"
        log_level: str = "INFO"

        postgres_user: str = "lightwars"
        postgres_password: str = "lightwars_dev_only"
        postgres_db: str = "lightwars"
        postgres_host: str = "localhost"
        postgres_port: int = 5432

        redis_host: str = "localhost"
        redis_port: int = 6379

        readiness_timeout_s: float = 1.5

        @property
        def postgres_dsn(self) -> str:
            return (
                f"postgresql://{self.postgres_user}:{self.postgres_password}"
                f"@{self.postgres_host}:{self.postgres_port}/{self.postgres_db}"
            )

else:

    class Settings(BaseModel):  # type: ignore[no-redef]
        app_env: str = Field(default_factory=lambda: os.getenv("APP_ENV", "development"))
        app_version: str = Field(default_factory=lambda: os.getenv("APP_VERSION", "0.1.0"))
        log_level: str = Field(default_factory=lambda: os.getenv("LOG_LEVEL", "INFO"))

        postgres_user: str = Field(default_factory=lambda: os.getenv("POSTGRES_USER", "lightwars"))
        postgres_password: str = Field(
            default_factory=lambda: os.getenv("POSTGRES_PASSWORD", "lightwars_dev_only")
        )
        postgres_db: str = Field(default_factory=lambda: os.getenv("POSTGRES_DB", "lightwars"))
        postgres_host: str = Field(default_factory=lambda: os.getenv("POSTGRES_HOST", "localhost"))
        postgres_port: int = Field(default_factory=lambda: int(os.getenv("POSTGRES_PORT", "5432")))

        redis_host: str = Field(default_factory=lambda: os.getenv("REDIS_HOST", "localhost"))
        redis_port: int = Field(default_factory=lambda: int(os.getenv("REDIS_PORT", "6379")))

        readiness_timeout_s: float = 1.5

        @property
        def postgres_dsn(self) -> str:
            return (
                f"postgresql://{self.postgres_user}:{self.postgres_password}"
                f"@{self.postgres_host}:{self.postgres_port}/{self.postgres_db}"
            )


def get_settings() -> Settings:
    return Settings()
