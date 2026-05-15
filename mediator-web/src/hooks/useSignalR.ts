import { useEffect } from 'react'
import * as signalR from '@microsoft/signalr'

export function useSignalR(groupId: string, onEvent: (event: string, data?: unknown) => void) {
  useEffect(() => {
    const conn = new signalR.HubConnectionBuilder()
      .withUrl(`${import.meta.env.VITE_API_URL ?? 'http://localhost:5000'}/hubs/session`)
      .withAutomaticReconnect().build()

    conn.on('PartnerStatusChanged', d => onEvent('PartnerStatusChanged', d))
    conn.on('SynthesisStarted', () => onEvent('SynthesisStarted'))
    conn.on('ReportsReady', () => onEvent('ReportsReady'))
    conn.on('SynthesisFailed', () => onEvent('SynthesisFailed'))

    conn.start().then(() => conn.invoke('JoinSession', groupId))
    return () => { conn.stop() }
  }, [groupId])
}
