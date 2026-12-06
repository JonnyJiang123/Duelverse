local s,id=GetID()
function s.initial_effect(c)
 local e=Effect.CreateEffect(c);e:SetCategory(CATEGORY_RECOVER);e:SetType(EFFECT_TYPE_ACTIVATE);e:SetCode(EVENT_FREE_CHAIN);e:SetTarget(s.target);e:SetOperation(function(e,tp) Duel.Recover(tp,1000,REASON_EFFECT) end);c:RegisterEffect(e)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk) if chk==0 then return true end Duel.SetTargetPlayer(tp);Duel.SetTargetParam(1000);Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,1000) end
