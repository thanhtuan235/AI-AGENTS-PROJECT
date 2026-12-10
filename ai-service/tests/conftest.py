import os

# Biến môi trường ưu tiên hơn .env (pydantic-settings), nên test luôn chạy cùng cấu hình
# dù máy có .env hay không:
os.environ["JWT_KEY"] = "test-key-chi-dung-cho-pytest-dai-hon-32-byte!!"
os.environ["USE_MOCK"] = "true"              # không gọi Backend thật khi chạy test
os.environ["ENABLE_WRITE_TOOLS"] = "false"
# Tắt Langfuse khi chạy test
os.environ["LANGFUSE_PUBLIC_KEY"] = ""
os.environ["LANGFUSE_SECRET_KEY"] = ""
