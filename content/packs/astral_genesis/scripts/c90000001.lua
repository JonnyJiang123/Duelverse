-- 星辉剑龙 · 阿斯特拉
local s,id=GetID()
function s.initial_effect(c)
    local e=Effect.CreateEffect(c)
    e:SetType(EFFECT_TYPE_FIELD); e:SetCode(EFFECT_SPSUMMON_PROC); e:SetProperty(EFFECT_FLAG_UNCOPYABLE)
    e:SetRange(LOCATION_HAND); e:SetCondition(s.summon_condition); c:RegisterEffect(e)
    local d=Effect.CreateEffect(c)
    d:SetCategory(CATEGORY_DESTROY); d:SetType(EFFECT_TYPE_IGNITION); d:SetProperty(EFFECT_FLAG_CARD_TARGET)
    d:SetRange(LOCATION_MZONE); d:SetCountLimit(1); d:SetTarget(s.destroy_target); d:SetOperation(s.destroy_operation); c:RegisterEffect(d)
end
function s.dragon(c) return c:IsFaceup() and c:IsRace(RACE_DRAGON) end
function s.summon_condition(e,c)
    if c==nil then return true end
    local p=c:GetControler()
    return Duel.GetLocationCount(p,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.dragon,p,LOCATION_MZONE,0,1,nil)
end
function s.destroy_target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
    if chkc then return chkc:IsControler(1-tp) and chkc:IsOnField() and chkc:IsSpellTrap() end
    if chk==0 then return Duel.IsExistingTarget(Card.IsSpellTrap,tp,0,LOCATION_ONFIELD,1,nil) end
    Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
    local g=Duel.SelectTarget(tp,Card.IsSpellTrap,tp,0,LOCATION_ONFIELD,1,1,nil)
    Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end
function s.destroy_operation(e,tp,eg,ep,ev,re,r,rp)
    local c=Duel.GetFirstTarget(); if c and c:IsRelateToEffect(e) then Duel.Destroy(c,REASON_EFFECT) end
end
