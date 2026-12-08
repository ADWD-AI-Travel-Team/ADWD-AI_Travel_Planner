import { useCallback, useEffect, useState, type Dispatch, type SetStateAction } from 'react'
import { getApiErrorMessage } from '../apis/errors'
import { getMemberProfile, replaceMemberInterests, type MemberProfile } from '../apis/member'

type UseProfileResult = {
  profile: MemberProfile | null
  draftInterests: string[]
  setDraftInterests: Dispatch<SetStateAction<string[]>>
  isLoading: boolean
  isSaving: boolean
  error: string | null
  refresh: () => Promise<boolean>
  saveInterests: () => Promise<boolean>
}

export function useProfile(): UseProfileResult {
  const [profile, setProfile] = useState<MemberProfile | null>(null)
  const [draftInterests, setDraftInterests] = useState<string[]>([])
  const [isLoading, setIsLoading] = useState(true)
  const [isSaving, setIsSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const refresh = useCallback(async () => {
    setIsLoading(true)
    setError(null)
    try {
      const currentProfile = await getMemberProfile()
      setProfile(currentProfile)
      setDraftInterests(currentProfile.interests)
      return true
    } catch (requestError) {
      setError(getApiErrorMessage(requestError, 'Could not load your profile.'))
      return false
    } finally {
      setIsLoading(false)
    }
  }, [])

  useEffect(() => {
    let active = true
    getMemberProfile()
      .then((currentProfile) => {
        if (!active) return
        setProfile(currentProfile)
        setDraftInterests(currentProfile.interests)
      })
      .catch((requestError: unknown) => {
        if (active) {
          setError(getApiErrorMessage(requestError, 'Could not load your profile.'))
        }
      })
      .finally(() => {
        if (active) setIsLoading(false)
      })

    return () => {
      active = false
    }
  }, [])

  const saveInterests = useCallback(async () => {
    setIsSaving(true)
    setError(null)
    try {
      const updatedProfile = await replaceMemberInterests(draftInterests)
      setProfile(updatedProfile)
      setDraftInterests(updatedProfile.interests)
      return true
    } catch (requestError) {
      setError(getApiErrorMessage(requestError, 'Could not save your interests.'))
      return false
    } finally {
      setIsSaving(false)
    }
  }, [draftInterests])

  return {
    profile,
    draftInterests,
    setDraftInterests,
    isLoading,
    isSaving,
    error,
    refresh,
    saveInterests,
  }
}
