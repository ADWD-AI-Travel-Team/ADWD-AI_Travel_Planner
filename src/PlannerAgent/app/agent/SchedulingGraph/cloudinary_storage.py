"""Authenticated Cloudinary JSON loaders for Graph 2 run data."""

from __future__ import annotations

import asyncio
import io
import json
import logging
import re
import time
from collections.abc import Mapping

import cloudinary.uploader
import cloudinary.utils
import httpx
from pydantic import SecretStr

from app.config import Settings

from .contracts import (
    ConfirmedContextStore,
    ContextLoadError,
    JsonObject,
    RunContext,
    RunContextLoader,
)

_RUN_ID_PATTERN = re.compile(r"[A-Za-z0-9_-]{1,128}\Z")
_CONFIRMED_REFERENCE_PATTERN = re.compile(
    r"cloudinary://([A-Za-z0-9_-]{1,128}_confirmed_places\.json)\Z"
)
logger = logging.getLogger(__name__)


class CloudinaryJsonClient:
    def __init__(
        self,
        *,
        cloud_name: str,
        api_key: str,
        api_secret: str,
        delivery_type: str = "authenticated",
        timeout_seconds: float = 10.0,
    ) -> None:
        if not cloud_name or not api_key or not api_secret:
            raise ContextLoadError("Cloudinary cloud name, API key, and API secret are required")
        if delivery_type not in {"authenticated", "private", "upload"}:
            raise ValueError("Unsupported Cloudinary delivery type")
        self._cloud_name = cloud_name
        self._api_key = api_key
        self._api_secret = api_secret
        self._delivery_type = delivery_type
        self._timeout_seconds = timeout_seconds

    @classmethod
    def from_settings(cls, settings: Settings) -> CloudinaryJsonClient:
        api_key = _secret_value(settings.cloudinary_api_key)
        api_secret = _secret_value(settings.cloudinary_api_secret)
        if not settings.cloudinary_cloud_name or not api_key or not api_secret:
            raise ContextLoadError(
                "CLOUDINARY_CLOUD_NAME, CLOUDINARY_API_KEY, and CLOUDINARY_API_SECRET are required"
            )
        return cls(
            cloud_name=settings.cloudinary_cloud_name,
            api_key=api_key,
            api_secret=api_secret,
            delivery_type=settings.cloudinary_delivery_type,
        )

    async def load_json(self, public_id: str) -> JsonObject:
        logger.info("Downloading Cloudinary JSON asset (public_id=%s).", public_id)
        url = cloudinary.utils.private_download_url(
            public_id,
            "json",
            api_key=self._api_key,
            api_secret=self._api_secret,
            cloud_name=self._cloud_name,
            resource_type="raw",
            type=self._delivery_type,
            expires_at=int(time.time()) + 60,
        )
        try:
            async with httpx.AsyncClient(timeout=self._timeout_seconds) as client:
                response = await client.get(url)
                response.raise_for_status()
                payload = response.json()
        except httpx.HTTPError as error:
            response = getattr(error, "response", None)
            status_code = response.status_code if response is not None else None
            logger.error(
                "Cloudinary JSON download failed (public_id=%s, error_type=%s, status=%s).",
                public_id,
                type(error).__name__,
                status_code or "unavailable",
            )
            raise ContextLoadError(
                f"Cloudinary JSON download failed ({type(error).__name__})"
            ) from error
        except ValueError as error:
            logger.error("Cloudinary returned invalid JSON (public_id=%s).", public_id)
            raise ContextLoadError("Cloudinary returned invalid JSON") from error
        if not isinstance(payload, Mapping):
            logger.error("Cloudinary JSON asset is not an object (public_id=%s).", public_id)
            raise ContextLoadError("Cloudinary JSON asset must contain a JSON object")
        logger.info(
            "Downloaded Cloudinary JSON asset (public_id=%s, top_level_fields=%s).",
            public_id,
            len(payload),
        )
        return dict(payload)

    async def upload_json(self, public_id: str, payload: JsonObject) -> None:
        if not public_id.endswith(".json") or not re.fullmatch(
            r"[A-Za-z0-9_-]{1,128}\.json", public_id
        ):
            raise ValueError("Cloudinary JSON public ID must be a safe .json name")

        content = json.dumps(payload, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
        file = io.BytesIO(content)

        try:
            result = await asyncio.to_thread(
                cloudinary.uploader.upload,
                file,
                resource_type="raw",
                public_id=public_id,
                type=self._delivery_type,
                overwrite=True,
                invalidate=True,
                filename_override=public_id,
                cloud_name=self._cloud_name,
                api_key=self._api_key,
                api_secret=self._api_secret,
            )
        except Exception as error:
            logger.exception(
                "Cloudinary JSON upload failed (public_id=%s, error_type=%s).",
                public_id,
                type(error).__name__,
            )
            raise RuntimeError(f"Cloudinary JSON upload failed ({type(error).__name__})") from error

        if not isinstance(result, dict) or result.get("public_id") != public_id:
            logger.error(
                "Cloudinary upload response did not confirm asset (public_id=%s).",
                public_id,
            )
            raise RuntimeError("Cloudinary did not confirm the requested JSON asset upload")
        logger.info("Cloudinary JSON upload confirmed (public_id=%s).", public_id)


class CloudinaryRunContextLoader(RunContextLoader):
    def __init__(self, storage: CloudinaryJsonClient) -> None:
        self._storage = storage

    @classmethod
    def from_settings(cls, settings: Settings) -> CloudinaryRunContextLoader:
        return cls(CloudinaryJsonClient.from_settings(settings))

    async def load_run_context(self, run_id: str) -> RunContext:
        if not _RUN_ID_PATTERN.fullmatch(run_id):
            raise ContextLoadError("Run ID contains unsupported characters")
        context = await self._storage.load_json(f"{run_id}_group_context.json")
        if context.get("runId") != run_id:
            raise ContextLoadError("Group context does not match the requested run")

        trip_request = context.get("tripRequest")
        traveler_aliases = context.get("travelerAliases")
        traveler_interests = context.get("travelerInterests")
        member_caps = context.get("memberCaps")
        group_budget = context.get("groupBudgetVnd")
        if (
            not isinstance(trip_request, dict)
            or not isinstance(traveler_aliases, list)
            or not isinstance(traveler_interests, list)
            or not isinstance(member_caps, dict)
            or type(group_budget) is not int
        ):
            raise ContextLoadError("Group context is missing required planning fields")
        if any(not isinstance(alias, str) for alias in traveler_aliases):
            raise ContextLoadError("Group context contains invalid traveler aliases")
        if any(not isinstance(interest, dict) for interest in traveler_interests):
            raise ContextLoadError("Group context contains invalid traveler interests")
        if any(
            not isinstance(alias, str) or type(cap) is not int for alias, cap in member_caps.items()
        ):
            raise ContextLoadError("Group context contains invalid member caps")

        return RunContext(
            confirmed_context_ref=f"cloudinary://{run_id}_confirmed_places.json",
            trip_request=trip_request,
            traveler_aliases=traveler_aliases,
            traveler_interests=traveler_interests,
            member_caps=member_caps,
            group_budget=group_budget,
            tool_calls=_optional_counter(context, "toolCalls"),
            repair_rounds=_optional_counter(context, "repairRounds"),
            active_execution_ms=_optional_counter(context, "activeExecutionMs"),
        )


class CloudinaryConfirmedContextStore(ConfirmedContextStore):
    def __init__(self, storage: CloudinaryJsonClient) -> None:
        self._storage = storage

    @classmethod
    def from_settings(cls, settings: Settings) -> CloudinaryConfirmedContextStore:
        return cls(CloudinaryJsonClient.from_settings(settings))

    async def load_json(self, trusted_reference: str) -> JsonObject:
        match = _CONFIRMED_REFERENCE_PATTERN.fullmatch(trusted_reference)
        if match is None:
            raise ContextLoadError("Confirmed-context reference is invalid")
        return await self._storage.load_json(match.group(1))


def _secret_value(value: SecretStr | None) -> str | None:
    if value is None:
        return None
    return value.get_secret_value()


def _optional_counter(context: JsonObject, key: str) -> int:
    value = context.get(key, 0)
    if type(value) is not int or value < 0:
        raise ContextLoadError(f"Group context contains an invalid {key} counter")
    return value
