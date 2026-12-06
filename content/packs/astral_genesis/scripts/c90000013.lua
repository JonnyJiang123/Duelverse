-- 星辉天穹裁决龙
local s,id=GetID()
function s.initial_effect(c)
    Synchro.AddProcedure(c,nil,1,1,Synchro.NonTuner(nil),1,99)
    c:EnableReviveLimit()
    local e=Effect.CreateEffect(c);e:SetCategory(CATEGORY_NEGATE);e:SetType(EFFECT_TYPE_QUICK_O)
    e:SetCode(EVENT_CHAINING);e:SetRange(LOCATION_MZONE);e:SetCountLimit(1)
    e:SetCondition(s.condition);e:SetTarget(s.target);e:SetOperation(s.operation);c:RegisterEffect(e)
end
function s.condition(e,tp,eg,ep,ev,re,r,rp) return rp==1-tp and re:IsActiveType(TYPE_SPELL) and Duel.IsChainNegatable(ev) end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
    if chk==0 then return true end;Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
end
function s.operation(e,tp,eg,ep,ev,re,r,rp) Duel.NegateActivation(ev) end
