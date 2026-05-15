from fastapi import FastAPI
from pydantic import BaseModel
from agents.coach import get_coach_response
from pipeline import run_synthesis

app = FastAPI(title="Mediator AI")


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


@app.get("/health")
async def health():
    return {"status": "ok"}
