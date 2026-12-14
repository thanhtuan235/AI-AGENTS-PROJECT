from langgraph.graph import StateGraph, START, END
from langgraph.checkpoint.memory import MemorySaver
from langgraph.types import Checkpointer

from app.graph.state import NodeState
from app.graph.nodes import (
    rule_router, route_after_rule,
    faq_router, route_after_faq,
    llm_router, route_after_llm,
    greeting_node, faq_direct_node, faq_synth_node, route_after_synth,
    refuse_node, rag_node,
)

# ==========================================
# Phase 2: router 3 tầng (rule -> FAQ similarity -> LLM)
#
# START -> rule_router --greeting--> greeting_node ----------------------------> END
#              |       --injection--> refuse_node -------------------------------> END
#              v
#          faq_router --score>=HIGH, 1 mục--> faq_direct_node -------------------> END
#              |      --score>=HIGH, nhiều mục / LOW<=score<HIGH--> faq_synth_node
#              |                     (LLM tổng hợp + xác minh) --trả lời được--> END
#              |                                    '--không liên quan--> rag_node --> END
#              v  (score < LOW: không FAQ nào gần)
#          llm_router --rag--> rag_node (AI-04) ---------------------------------> END
#                     --other--> refuse_node ------------------------------------> END
#
# Luồng tool eOffice (list_my_requests, get_form_template, ...) vẫn ở nodes.py nhưng
# chưa nối vào graph: intent eoffice_task thuộc giai đoạn sau (contract §6).
# ==========================================


def build_graph(checkpointer: Checkpointer = None):
    builder = StateGraph(NodeState)

    for name, fn in [
        ("rule_router", rule_router),
        ("faq_router", faq_router),
        ("llm_router", llm_router),
        ("greeting_node", greeting_node),
        ("faq_direct_node", faq_direct_node),
        ("faq_synth_node", faq_synth_node),
        ("refuse_node", refuse_node),
        ("rag_node", rag_node),
    ]:
        builder.add_node(name, fn)

    builder.add_edge(START, "rule_router")
    builder.add_conditional_edges("rule_router", route_after_rule,
                                  ["greeting_node", "refuse_node", "faq_router"])
    builder.add_conditional_edges("faq_router", route_after_faq,
                                  ["faq_direct_node", "faq_synth_node", "llm_router"])
    builder.add_conditional_edges("llm_router", route_after_llm, ["rag_node", "refuse_node"])
    builder.add_conditional_edges("faq_synth_node", route_after_synth,
                                  {"end": END, "rag_node": "rag_node"})

    for terminal in ("greeting_node", "faq_direct_node", "refuse_node", "rag_node"):
        builder.add_edge(terminal, END)

    return builder.compile(checkpointer=checkpointer)


checkpointer = MemorySaver()
graph = build_graph(checkpointer)
