from app.config import settings
from app.clients.types import ToolResult, NOT_FOUND_MSG
from app.clients.backend_client import BackendClient
from app.clients.mock_backend_client import MockBackendClient

_client = None

def get_backend_client():
    global _client
    if _client is None:
        _client = (MockBackendClient() if settings.use_mock
                   else BackendClient(settings.chatbot_backend_url, settings.backend_timeout,
                                 settings.service_key))
    return _client

async def close_backend_client():
    global _client
    if _client is not None:
        await _client.aclose()
        _client = None