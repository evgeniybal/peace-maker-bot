import logging
import sys

_FORMAT = "%(asctime)s %(levelname)s [%(name)s] %(message)s"


def get_logger(name: str) -> logging.Logger:
    """Stdout logger that shows up in container/Coolify logs.

    Each named logger gets its own stdout handler at INFO and does not
    propagate, so output is guaranteed regardless of how uvicorn configured
    the root logger, and lines aren't duplicated.
    """
    logger = logging.getLogger(f"mediator.{name}")
    if not logger.handlers:
        handler = logging.StreamHandler(sys.stdout)
        handler.setFormatter(logging.Formatter(_FORMAT))
        logger.addHandler(handler)
        logger.setLevel(logging.INFO)
        logger.propagate = False
    return logger
