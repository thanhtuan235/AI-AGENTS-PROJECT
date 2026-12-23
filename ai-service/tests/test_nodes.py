import time, jwt
from app.config import settings
from app.core.security import UserContext
from app.graph import nodes


def _config():
    token = jwt.encode({"sub": "3", "role": "Employee", "dept_id": 1, "iss": settings.jwt_issuer,
                        "aud": settings.jwt_audience, "exp": int(time.time()) + 600},
                       settings.jwt_key, algorithm="HS256")
    return {"configurable": {"user": UserContext(user_id=3, role="Employee", dept_id=1, token=token)}}


async def test_workflow_steps_dung_chi_tiet_don():
    out = await nodes.get_workflow_steps_node({"tool_args": {"request_id": 101}}, _config())
    assert out["tool_result"]["success"] is True
    assert out["tool_result"]["data"]["id"] == 101


async def test_workflow_steps_thieu_ma_don():
    out = await nodes.get_workflow_steps_node({"tool_args": {}}, _config())
    assert out["tool_result"]["error"]["code"] == "VALIDATION_ERROR"


async def test_write_tool_tat_tra_cau_chua_ho_tro():
    out = await nodes.create_request_node({})
    assert out["answer"] == nodes.WRITE_DISABLED_MSG
