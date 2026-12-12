import os
from dotenv import load_dotenv, find_dotenv
from pathlib import Path

load_dotenv(find_dotenv(usecwd=True))

def _env(name: str, default: str = "") -> str:
    return (os.getenv(name) or default).strip()   

EOFFICE_BASE_URL = _env("EOFFICE_MOCK_URL", "http://localhost:5200")
BACKEND_BASE_URL = _env("CHATBOT_BACKEND_URL", "http://localhost:5100")
SERVICE_KEY      = _env("SERVICE_KEY")
EMBED_BASE_URL   = _env("EMBEDDING_BASE_URL", "http://localhost:11434")
EMBED_MODEL      = _env("EMBEDDING_MODEL", "bge-m3")
EMBED_DIM        = int(_env("EMBEDDING_DIM", "1024"))
CHUNK_SIZE       = int(_env("CHUNK_SIZE", "450"))
CHUNK_OVERLAP    = int(_env("CHUNK_OVERLAP", "80"))

REPO_ROOT = Path(__file__).resolve().parents[3]

def _path(name: str, default: str) -> Path:
    p = Path(_env(name, default))
    return p if p.is_absolute() else REPO_ROOT / p

DOCUMENTS_CSV = _path("DOCUMENTS_CSV", "data/documents.csv")
DOCUMENTS_DIR = _path("DOCUMENTS_DIR", "data/documents")
FAQ_SEED_PATH = _path("FAQ_SEED_PATH", "data/faq_seed.csv")

if not SERVICE_KEY:
    raise RuntimeError("Thiếu SERVICE_KEY trong .env")