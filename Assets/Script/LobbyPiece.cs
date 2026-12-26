using System;
using UnityEngine;
using UnityEngine.EventSystems;

// One thing in the lobby that can be dragged, clicked or dropped on. CrawlerRoom decides what a drop means.
public sealed class LobbyPiece : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler,
    IEndDragHandler, IDropHandler, IPointerEnterHandler, IPointerExitHandler
{
    public enum Kind { Hero, Rank, Player, Zone }
    public Kind kind;
    public int index;
    public Action<LobbyPiece> Clicked, Hovered;
    public Func<LobbyPiece,bool> Grabbed;
    public Action<Vector2> Dragged;
    public Action Released;
    public Action<LobbyPiece,LobbyPiece> Dropped;
    bool dragging;

    public void OnPointerEnter(PointerEventData e) => Hovered(this);
    public void OnPointerExit(PointerEventData e) => Hovered(null);
    public void OnPointerClick(PointerEventData e)
    {
        if (e.button==PointerEventData.InputButton.Left && !e.dragging) Clicked(this);
    }
    public void OnBeginDrag(PointerEventData e)
    {
        dragging=e.button==PointerEventData.InputButton.Left && Grabbed(this);
        if (!dragging) return;
        e.eligibleForClick=false;
        Dragged(e.position);
    }
    public void OnDrag(PointerEventData e) { if (dragging) Dragged(e.position); }
    public void OnEndDrag(PointerEventData e)
    {
        if (dragging) Released();
        dragging=false;
    }
    public void OnDrop(PointerEventData e)
    {
        if (e.pointerDrag && e.pointerDrag.TryGetComponent<LobbyPiece>(out var source) && source.dragging && source!=this)
            Dropped(source,this);
    }
}
