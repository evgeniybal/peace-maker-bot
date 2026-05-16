import openai
from fastapi import FastAPI, HTTPException
from pydantic import BaseModel
from agents.coach import get_coach_response
from agents.joint_mediator import get_joint_mediator_response
from pipeline import run_synthesis

app = FastAPI(title="Mediator AI")


@app.exception_handler(openai.APIError)
async def anthropic_error_handler(request, exc):
    raise HTTPException(status_code=502, detail="AI service unavailable")


class CoachRequest(BaseModel):
    display_name: str
    dialog: list[dict]


class SynthesisRequest(BaseModel):
    dialog_a: list[dict]
    dialog_b: list[dict]


@app.post("/coach/message")
async def coach_message(req: CoachRequest):
    return await get_coach_response(req.display_name, req.dialog)


@app.post("/synthesize")
async def synthesize(req: SynthesisRequest):
    return await run_synthesis(req.dialog_a, req.dialog_b)


class JointMessageRequest(BaseModel):
    dialog_a: list[dict]
    dialog_b: list[dict]
    shared_report: str
    joint_history: list[dict]


@app.post("/joint/message")
async def joint_message(req: JointMessageRequest):
    response = await get_joint_mediator_response(
        req.dialog_a, req.dialog_b, req.shared_report, req.joint_history
    )
    return {"response": response}


@app.get("/health")
async def health():
    return {"status": "ok"}
