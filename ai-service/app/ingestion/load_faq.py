import argparse, csv, json, logging, os
from . import settings as s
from .clients import BackendClient
from .embedder import embed

log = logging.getLogger("faq")

def _variants(r):
    v = (r.get("variants_json") or "").strip()
    return [x.strip() for x in json.loads(v) if x.strip()] if v else []

def main(batch=50, dry_run=False):
    logging.basicConfig(level=logging.INFO, format="%(levelname)s %(message)s")
    logging.getLogger("httpx").setLevel(logging.WARNING)
    with open(s.FAQ_SEED_PATH, encoding="utf-8-sig", newline="") as f:
        rows = [r for r in csv.DictReader(f)
                if r.get("question", "").strip() and (r.get("status") or "Active") == "Active"]

    be, created, updated = (None if dry_run else BackendClient()), 0, 0
    for i in range(0, len(rows), batch):
        part = rows[i:i + batch]
        texts = []
        for r in part:
            texts.append(r["question"].strip())
            texts.extend(_variants(r))
        vecs, k, items = embed(texts), 0, []
        for r in part:
            item = {"question": r["question"].strip(),
                    "answer": r["answer"].strip(),
                    "topic": r.get("topic") or "chung",
                    "tags": [t for t in (r.get("faq_id"), r.get("source_doc")) if t],
                    "accessLevel": r.get("access_level") or "Public",
                    "embedding": vecs[k], "variants": []}
            k += 1
            for v in _variants(r):
                item["variants"].append({"text": v, "embedding": vecs[k]}); k += 1
            items.append(item)

        if dry_run:
            os.makedirs("out", exist_ok=True)
            with open(f"out/faq_batch_{i // batch}.json", "w", encoding="utf-8") as f:
                json.dump({"items": items}, f, ensure_ascii=False)
            created += len(items); continue
        res = be.import_faqs(items)                  # I7
        created += res["created"]; updated += res["updated"]
    log.info("FAQ: %d tạo mới, %d cập nhật%s", created, updated, " (dry-run)" if dry_run else "")

if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--dry-run", action="store_true")
    main(dry_run=ap.parse_args().dry_run)