import io, re, unicodedata
from pypdf import PdfReader
from docx import Document

def parse(data: bytes, filename: str) -> str:
    ext = filename.lower().rsplit(".", 1)[-1]
    if ext == "pdf":
        return "\n".join(p.extract_text() or "" for p in PdfReader(io.BytesIO(data)).pages)
    if ext == "docx":
        d = Document(io.BytesIO(data))
        parts = [p.text for p in d.paragraphs]
        for t in d.tables:                       # giữ nội dung bảng
            for row in t.rows:
                parts.append(" | ".join(c.text.strip() for c in row.cells))
        return "\n".join(parts)
    if ext in ("txt", "md"):
        return data.decode("utf-8-sig", errors="replace")
    raise ValueError(f"Định dạng không hỗ trợ: .{ext}")

_PAGE = re.compile(r"^\s*(Trang\s*)?\d+(\s*/\s*\d+)?\s*$", re.I)

def clean(text: str) -> str:
    text = unicodedata.normalize("NFC", text)    # tiếng Việt dựng sẵn, tránh lệch khi so khớp
    lines = []
    for ln in text.splitlines():
        ln = re.sub(r"[ \t\u00a0]+", " ", ln).strip()
        if _PAGE.match(ln):
            continue                             # bỏ số trang
        lines.append(ln)
    text = "\n".join(lines)
    return re.sub(r"\n{3,}", "\n\n", text).strip()