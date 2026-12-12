import re
from . import settings as s

_HEAD = re.compile(r"^(Chương|Điều|Mục|Phần)\s+[\dIVXLC]+", re.I)

def count_tokens(t: str) -> int:
    return int(len(t.split()) * 1.3) + 1          # ước lượng; đủ dùng cho Phase 2

def _split_long(p: str, size: int) -> list[str]:
    sents, out, cur = re.split(r"(?<=[.!?;])\s+", p), [], ""
    for st in sents:
        if cur and count_tokens(cur + " " + st) > size:
            out.append(cur); cur = st
        else:
            cur = f"{cur} {st}".strip()
    return out + ([cur] if cur else [])

def chunk_text(text: str, size=s.CHUNK_SIZE, overlap=s.CHUNK_OVERLAP) -> list[str]:
    paras = []
    for p in (x.strip() for x in text.split("\n") if x.strip()):
        paras += _split_long(p, size) if count_tokens(p) > size else [p]

    chunks, cur = [], []
    def flush():
        if cur:
            chunks.append("\n".join(cur))
    for p in paras:
        cur_tok = count_tokens("\n".join(cur)) if cur else 0
        if cur and (_HEAD.match(p) or cur_tok + count_tokens(p) > size):
            flush()
            tail, t = [], 0                       # overlap: mang theo vài đoạn cuối
            for q in reversed(cur):
                t += count_tokens(q)
                if t > overlap or _HEAD.match(p):
                    break
                tail.insert(0, q)
            cur = tail
        cur.append(p)
    flush()
    return chunks