from functools import lru_cache
from pathlib import Path

from pydantic import AliasChoices, Field
from pydantic_settings import BaseSettings, SettingsConfigDict

# ai-service/app/config.py -> parents[2] = thư mục gốc repo (nơi đặt .env chung)
ROOT_ENV = Path(__file__).resolve().parents[2] / ".env"
LOCAL_ENV = Path(__file__).resolve().parents[1] / ".env"  # tùy chọn, để ghi đè riêng


class Settings(BaseSettings):
    model_config = SettingsConfigDict(
        env_file=(ROOT_ENV, LOCAL_ENV),  # file sau ghi đè file trước
        env_file_encoding="utf-8",
        extra="ignore",                  # .env chung có biến của .NET → bỏ qua
    )

    # Ollama
    ollama_base_url: str = "http://localhost:11434/v1"
    ollama_api_key: str = "ollama"
    ollama_model: str = "qwen2.5:3b"
    embedding_model: str = "bge-m3"
    embedding_dim: int = 1024

    # Langfuse
    langfuse_public_key: str | None = None
    langfuse_secret_key: str | None = None
    # Đọc LANGFUSE_HOST; chấp nhận cả LANGFUSE_BASE_URL (tên cũ trong README)
    langfuse_host: str = Field("https://cloud.langfuse.com",
                               validation_alias=AliasChoices("LANGFUSE_HOST", "LANGFUSE_BASE_URL"))

    # JWT (dùng ở A3)
    jwt_key: str = ""
    jwt_issuer: str = "eoffice-mock"
    jwt_audience: str = "eoffice-chatbot"

    # Backend (dùng ở A4)
    chatbot_backend_url: str = "http://localhost:5100"
    backend_timeout: float = 10.0          # BACKEND_TIMEOUT trong .env

    # CORS: Angular gọi thẳng POST /chat từ trình duyệt
    frontend_url: str = "http://localhost:4200"   # FRONTEND_URL trong .env

    # Cờ
    use_mock: bool = True
    enable_write_tools: bool = False


@lru_cache
def get_settings() -> Settings:
    return Settings()

settings = get_settings()
