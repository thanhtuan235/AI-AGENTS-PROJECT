import re
import httpx
from . import settings as s

class ApiError(Exception):
    pass

def _unwrap(r: httpx.Response):
    try:
        body = r.json()
    except ValueError:
        r.raise_for_status()
        raise ApiError(f"Response không phải JSON ({r.status_code})")
    if r.status_code >= 400 or not body.get("success"):
        err = body.get("error") or {}
        raise ApiError(f"{r.status_code} {err.get('code')}: {err.get('message')}")
    return body["data"]

class EOfficeClient:
    def __init__(self):
        self.c = httpx.Client(base_url=s.EOFFICE_BASE_URL,
                              headers={"X-Service-Key": s.SERVICE_KEY}, timeout=60)

    def list_documents(self, usage_status="Active"):                 # D1
        return _unwrap(self.c.get("/api/eoffice/documents",
                                  params={"usageStatus": usage_status}))

    def download_file(self, document_id: int):                       # D2 (binary, không envelope)
        r = self.c.get(f"/api/eoffice/documents/{document_id}/file")
        if r.status_code != 200:
            _unwrap(r)
        cd = r.headers.get("content-disposition", "")
        m = re.search(r"filename\*?=(?:UTF-8'')?\"?([^\";]+)", cd)
        return r.content, (m.group(1) if m else None)

class BackendClient:
    def __init__(self):
        self.c = httpx.Client(base_url=s.BACKEND_BASE_URL,
                              headers={"X-Service-Key": s.SERVICE_KEY}, timeout=120)

    def set_status(self, document_id, version, status, error=None):  # I6
        body = {"version": version, "status": status}
        if error:
            body["error"] = error[:1000]
        return _unwrap(self.c.patch(f"/internal/knowledge/{document_id}/status", json=body))

    def upsert_chunks(self, payload):                                 # I5
        return _unwrap(self.c.post("/internal/knowledge/chunks", json=payload))

    def import_faqs(self, items):                                     # I7
        return _unwrap(self.c.post("/internal/faqs/import", json={"items": items}))


### FOR TESTING ONLY AI SERVICE WHEN BE NOT DONE
import csv, re as _re
from pathlib import Path

class LocalEOffice:
    """Giả lập D1/D2 từ data/documents.csv + data/documents (chỉ để test).
    documentId = số thứ tự dòng (1..n), BE seed phải theo cùng thứ tự."""
    def __init__(self, csv_path=None, files_dir=None):
        self.csv_path = Path(csv_path or s.DOCUMENTS_CSV)
        self.files_dir = Path(files_dir or s.DOCUMENTS_DIR)

    def list_documents(self, usage_status="Active"):
        with open(self.csv_path, encoding="utf-8-sig", newline="") as f:
            rows = list(csv.DictReader(f))
        docs = []
        for i, r in enumerate(rows, start=1):
            if (r.get("status") or "Active").strip() != usage_status:
                continue
            split = lambda v: [x.strip() for x in _re.split(r"[;|]", v or "") if x.strip()]
            docs.append({
                "documentId": i,
                "documentCode": r["doc_code"],
                "title": r["title"],
                "documentType": "QuyDinh",
                "category": r["category"],
                "version": r["version"],
                "effectiveDate": r.get("effective_date") or None,
                "expiryDate": None,
                "issuingDepartment": r.get("issuing_unit"),
                "accessLevel": r["access_level"],
                "allowedRoles": split(r.get("allowed_roles")),
                "allowedDepartments": split(r.get("department_code")),
                "fileName": r["file_name"],
                "fileUrl": None,
            })
        return docs

    def download_file(self, document_id: int):
        doc = next(d for d in self.list_documents() if d["documentId"] == document_id)
        p = self.files_dir / doc["fileName"]
        if not p.exists():
            raise FileNotFoundError(p)
        return p.read_bytes(), p.name