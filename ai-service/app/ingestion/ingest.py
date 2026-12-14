import argparse, json, logging, os
from .clients import EOfficeClient, BackendClient, LocalEOffice
from .parser import parse, clean
from .chunker import chunk_text, count_tokens
from .embedder import embed

log = logging.getLogger("ingest")

def build_payload(doc, chunks, vecs):
    return {
        "documentId": doc["documentId"],
        "version": doc["version"],
        "metadata": {
            "documentCode": doc.get("documentCode"),
            "title": doc["title"],
            "documentType": doc.get("documentType"),
            "category": doc.get("category"),
            "effectiveDate": doc.get("effectiveDate"),
            "expiryDate": doc.get("expiryDate"),
            "issuingUnit": doc.get("issuingDepartment"),
            "accessLevel": doc.get("accessLevel"),
            "sourceUrl": doc.get("fileUrl"),
        },
        "access": {"roles": doc.get("allowedRoles") or [],
                   "departments": doc.get("allowedDepartments") or []},
        "chunks": [{"chunkIndex": i, "content": c, "embedding": v,
                    "tokenCount": count_tokens(c)}
                   for i, (c, v) in enumerate(zip(chunks, vecs))],
    }

def ingest_one(doc, eo, be, dry_run=False):
    did, ver = doc["documentId"], doc["version"]
    if not dry_run:
        be.set_status(did, ver, "Indexing")                       # I6
    try:
        data, fname = eo.download_file(did)                       # D2
        text = clean(parse(data, fname or doc["fileName"]))
        if not text:
            raise ValueError("Không trích được nội dung")
        chunks = chunk_text(text)
        # Ghép title vào text để embedding nhận ra văn bản; DB chỉ lưu content
        vecs = embed([f"{doc['title']}\n{c}" for c in chunks])
        payload = build_payload(doc, chunks, vecs)
        if dry_run:
            os.makedirs("out", exist_ok=True)
            with open(f"out/doc_{did}.json", "w", encoding="utf-8") as f:
                json.dump(payload, f, ensure_ascii=False)
            log.info("DRY %s: %d chunks", did, len(chunks)); return True
        res = be.upsert_chunks(payload)                           # I5
        log.info("OK %s v%s: %s chunks", did, ver, res["chunkCount"]); return True
    except Exception as e:
        log.error("FAIL %s: %s", did, e)
        if not dry_run:
            try:
                be.set_status(did, ver, "Failed", str(e))         # I6
            except Exception as e2:
                log.error("Không cập nhật được Failed: %s", e2)
        return False

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--doc-id", type=int, help="chỉ index 1 văn bản")
    ap.add_argument("--dry-run", action="store_true", help="không gọi BE, ghi JSON ra out/")
    ap.add_argument("--local", action="store_true", help="đọc documents.csv thay vì gọi eOffice")
    ap.add_argument("--csv", default=None)
    ap.add_argument("--files-dir", default=None)
    a = ap.parse_args()
    logging.basicConfig(level=logging.INFO, format="%(levelname)s %(message)s")
    logging.getLogger("httpx").setLevel(logging.WARNING)

    eo = LocalEOffice() if a.local else EOfficeClient()
    be = BackendClient()
    docs = eo.list_documents()                                    # D1
    if a.doc_id:
        docs = [d for d in docs if d["documentId"] == a.doc_id]
    ok = sum(ingest_one(d, eo, be, a.dry_run) for d in docs)
    log.info("Xong: %d/%d thành công", ok, len(docs))

if __name__ == "__main__":
    main()